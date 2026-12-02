"""Fake proc/fs/exec only: never runs sudo, perf or a real root launch."""
import copy
import hashlib
import os
from pathlib import Path
import stat
import tempfile
import types
import unittest
import root_launcher as r


class Fixture:
    def __init__(self):
        self.script = '/workspace/' + r.RELATIVE_SCRIPT
        self.code = b'reviewed fixed launcher source'
        self.proof = dict(version=1, context=dict(ci=True, repository='ikihiki/Lumyte', ref=r.REF, workspace='/workspace', runnerTemp='/runner-temp', sourceSha='a'*40, launcherSha256=hashlib.sha256(self.code).hexdigest()), perf='/usr/lib/linux-tools/6.8/perf', privateRoot='/runner-temp/lumyte-private-native-test', browser=dict(pid=100, startTicks='100', executable='/chrome/chrome'), gpu=dict(pid=101, startTicks='200', uid=1001, executable='/chrome/chrome', type='gpu-process'), ancestry=[dict(pid=100, ppid=99, startTicks='100', executable='/chrome/chrome'), dict(pid=101, ppid=100, startTicks='200', executable='/chrome/chrome')], namespace='mnt:[123]')
        self.actual = copy.deepcopy(self.proof['ancestry'])
        self.uids = {100: [1001]*4, 101: [1001]*4}
        self.namespace = 'mnt:[123]'
        self.executed, self.closed, self.opened = [], [], []
        self.perf_mode = stat.S_IFREG | 0o755

    def info(self, path):
        if path == self.script:
            return types.SimpleNamespace(st_mode=stat.S_IFREG | 0o644, st_uid=1001)
        if path == self.proof['perf']:
            return types.SimpleNamespace(st_mode=self.perf_mode, st_uid=0)
        return types.SimpleNamespace(st_mode=stat.S_IFDIR | 0o755, st_uid=0)

    def read(self, path, cap):
        if path == self.script:
            return self.code
        pid = int(path.split('/')[2])
        item = next(item for item in self.actual if item['pid'] == pid)
        if path.endswith('/stat'):
            fields = ['S', item['ppid'], 0, 0, 0, 0, 0, 0, 0, 0, 0, 12, 3, 0, 0, 0, 0, 4, 0, item['startTicks']]
            return (str(pid) + ' (chrome) ' + ' '.join(map(str, fields))).encode()
        if path.endswith('/status'):
            return ('Uid:' + chr(9) + ' '.join(map(str, self.uids[pid]))).encode()
        if path.endswith('/cmdline'):
            return b'chrome --type=gpu-process'
        raise AssertionError(path)

    def link(self, path):
        if path.endswith('/ns/mnt'):
            return self.namespace
        pid = int(path.split('/')[2])
        return next(item for item in self.actual if item['pid'] == pid)['executable']

    def launch(self, proof=None, **overrides):
        def open_private(path, uid):
            self.opened.append((path, uid))
            return 7
        options = dict(euid=lambda: 0, read=self.read, link=self.link, info=self.info, canonical=lambda path: path,
                       open_private=open_private, chdir=lambda fd: None, close=self.closed.append,
                       exec_perf=lambda *args: self.executed.append(args), script_path=self.script)
        options.update(overrides)
        return r.run(self.proof if proof is None else proof, {'SUDO_UID': '1001'}, **options)


class RootLauncherTests(unittest.TestCase):
    def test_valid_actual_tree_runs_only_fixed_gpu_record(self):
        f = Fixture()
        self.assertEqual(f.launch(), 0)
        perf, args, env = f.executed[0]
        self.assertEqual(perf, f.proof['perf'])
        self.assertEqual(args[-4:], ['-o', 'gpu.perf.data', '-p', '101'])
        self.assertEqual(args[args.index('--call-graph')+1], 'fp')
        self.assertIn('--no-inherit', args)
        self.assertNotIn('-a', args)
        self.assertNotIn('--all-cpus', args)
        self.assertFalse(any('dwarf' in arg or 'regs' in arg for arg in args))
        self.assertEqual(env['DEBUGINFOD_URLS'], '')
        self.assertNotIn('SUDO_UID', env)
        self.assertEqual(f.opened, [(f.proof['privateRoot'], 1001)])
        self.assertEqual(f.closed, [7])

    def test_actual_gpu_or_browser_identity_mutations_never_exec(self):
        for index in (0, 1):
            for field, value in [('startTicks', '999'), ('ppid', 555), ('executable', '/other/chrome')]:
                with self.subTest(index=index, field=field):
                    f = Fixture(); f.actual[index][field] = value
                    with self.assertRaises(ValueError): f.launch()
                    self.assertEqual(f.executed, [])

    def test_all_four_uid_columns_and_namespace_are_bound_to_sudo_caller(self):
        for pid in (100, 101):
            for column in range(4):
                f = Fixture(); f.uids[pid][column] = 2002
                with self.assertRaises(ValueError): f.launch()
                self.assertEqual(f.executed, [])
        f = Fixture(); f.namespace = 'mnt:[999]'
        with self.assertRaises(ValueError): f.launch()
        self.assertEqual(f.executed, [])

    def test_each_untrusted_proof_field_is_checked_and_unknown_keys_rejected(self):
        changes = [lambda p: p['gpu'].update(uid=2002), lambda p: p['gpu'].update(pid=999), lambda p: p['gpu'].update(startTicks='201'), lambda p: p['browser'].update(startTicks='101'), lambda p: p.update(namespace='mnt:[999]'), lambda p: p.update(perf='/tmp/perf'), lambda p: p.update(privateRoot='/runner-temp/not-private'), lambda p: p.update(rawCommand='/bin/sh'), lambda p: p['context'].update(ref='refs/heads/main'), lambda p: p['ancestry'][1].update(ppid=999), lambda p: p['context'].update(launcherSha256='0'*64)]
        for change in changes:
            f = Fixture(); proof = copy.deepcopy(f.proof); change(proof)
            with self.assertRaises((ValueError, StopIteration)): f.launch(proof)
            self.assertEqual(f.executed, [])

    def test_nonroot_zero_caller_uid_or_writable_perf_rejects(self):
        f = Fixture()
        with self.assertRaises(ValueError): f.launch(euid=lambda: 1001)
        f = Fixture(); f.perf_mode = stat.S_IFREG | 0o777
        with self.assertRaises(ValueError): f.launch()
        with self.assertRaises(ValueError): r.run({}, {'SUDO_UID': '0'}, euid=lambda: 0)

    def test_missing_proc_or_gpu_type_is_unknown_not_exec(self):
        f = Fixture()
        with self.assertRaises(OSError): f.launch(read=lambda *args: (_ for _ in ()).throw(OSError('private')))
        f = Fixture(); original = f.read
        with self.assertRaises(ValueError): f.launch(read=lambda path, cap: b'chrome --type=renderer' if path.endswith('/cmdline') else original(path, cap))
        self.assertEqual(f.executed, [])

    def test_private_directory_does_not_follow_symlinks_or_existing_outputs(self):
        with tempfile.TemporaryDirectory() as directory:
            base = Path(directory); actual = base/'private'; actual.mkdir(mode=0o700)
            fd = r.private_directory(str(actual), os.getuid()); os.close(fd)
            (base/'link').symlink_to(actual, target_is_directory=True)
            with self.assertRaises(OSError): r.private_directory(str(base/'link'), os.getuid())
            (actual/'gpu.perf.data').symlink_to(base/'outside')
            with self.assertRaises(ValueError): r.private_directory(str(actual), os.getuid())

    def test_bounded_json_rejects_duplicates_and_extra_bytes(self):
        with self.assertRaises(ValueError): r.parse_proof(b'{"version":1,"version":2}')
        with self.assertRaises(ValueError): r.parse_proof(b'x'*(r.MAX_PROOF+1))


if __name__ == '__main__':
    unittest.main()
