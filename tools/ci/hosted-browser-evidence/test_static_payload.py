"""Actual original manifest metadata tests; NOT full artifact verification."""
import copy, hashlib, io, json, tempfile, tarfile, unittest
from pathlib import Path
import static_payload as s
HERE=Path(__file__).parent
RAW=(HERE/'fixtures/original-producer-manifest.json').read_bytes()
ACTUAL=json.loads(RAW)
PINS=json.loads((HERE/'pins.json').read_text())

class MetadataTests(unittest.TestCase):
    def test_actual_original_manifest(self):
        self.assertEqual(hashlib.sha256(RAW).hexdigest(),PINS['manifestSha256'])
        self.assertEqual(ACTUAL['identity']['source_sha256'],'6f066323c75f7b9907bc3b309091f98b49ec222011eb4482d5c4ffe3b15aa70f')
        selected={n:e for n,e in ACTUAL['entries'].items() if n.startswith(s.PREFIX)}
        self.assertEqual(len(selected),205)
        self.assertEqual(sum(e['size'] for e in selected.values()),27453229)
        self.assertEqual({e['mode'] for e in selected.values()},{420,484,493})
        self.assertEqual({e['kind'] for e in ACTUAL['entries'].values()},{'file'})
        self.assertEqual(hashlib.sha256(s.canonical(ACTUAL)).hexdigest(),PINS['manifestSha256'])

    def try_manifest(self, manifest, expected):
        # Actual manifest/schema, optionally adversarial edits; synthetic tar ENVELOPE only.
        raw=s.canonical(manifest)
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);archive=root/'fixture.gz'
            with tarfile.open(archive,'w:gz') as tf:
                info=tarfile.TarInfo('manifest.json');info.mode=0o644;info.size=len(raw);tf.addfile(info,io.BytesIO(raw))
            pins=copy.deepcopy(PINS);pins['manifestSha256']=hashlib.sha256(raw).hexdigest()
            with archive.open('rb') as f:pins['tarSha256']=s.sha(f)
            with self.assertRaisesRegex(ValueError,expected):s.read_payload(archive,pins,root/'out')

    def test_actual_manifest_missing_payload_fails_closed(self):
        self.try_manifest(ACTUAL,'missing member')
    def test_actual_identity_changed(self):
        m=copy.deepcopy(ACTUAL);m['identity']['run']='1';self.try_manifest(m,'identity mismatch')
    def test_selected_link_rejected(self):
        m=copy.deepcopy(ACTUAL);next(e for n,e in m['entries'].items() if n.startswith(s.PREFIX))['kind']='link';self.try_manifest(m,'invalid selected metadata')
    def test_selected_hash_rejected(self):
        m=copy.deepcopy(ACTUAL);next(e for n,e in m['entries'].items() if n.startswith(s.PREFIX))['sha256']='invalid';self.try_manifest(m,'invalid selected SHA')
    def test_static_size_cap(self):
        m=copy.deepcopy(ACTUAL);next(e for n,e in m['entries'].items() if n.startswith(s.PREFIX))['size']=s.MAX_FILE+1;self.try_manifest(m,'invalid selected metadata')
    def test_missing_framework(self):
        m=copy.deepcopy(ACTUAL);m['entries']={n:e for n,e in m['entries'].items() if not(n.startswith(s.PREFIX+'_framework/') and n.endswith('.wasm'))};self.try_manifest(m,'count/bytes mismatch')
    def test_path_and_case_collision(self):
        for n in ['../bad','/absolute','workspace/../bad','workspace/a\\bad','workspace/a:bad']:
            m=copy.deepcopy(ACTUAL);m['entries'][n]={'kind':'file'};self.try_manifest(m,'unsafe')
        m=copy.deepcopy(ACTUAL);n=next(iter(m['entries']));m['entries'][n.upper()]=m['entries'][n];self.try_manifest(m,'case collision')
    def test_duplicate_json_keys(self):
        with self.assertRaisesRegex(ValueError,'duplicate'):json.loads('{"a":1,"a":2}'.replace(chr(20),''),object_pairs_hook=s.unique)
    def test_existing_output_rejected(self):
        with tempfile.TemporaryDirectory() as d:
            pins=copy.deepcopy(PINS);pins['tarSha256']='0'*64
            with self.assertRaisesRegex(ValueError,'fresh'):s.read_payload(Path('nonexistent'),pins,Path(d))
if __name__=='__main__':unittest.main()
