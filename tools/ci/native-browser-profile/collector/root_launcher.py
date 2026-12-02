"""Fixed reviewed CI launcher. No generic commands, argv or environment forwarding.
Root snapshots reduce the numeric-PID race; perf -p is NOT atomic pidfd binding.
"""
import hashlib
import json
import os
import re
import stat
import sys

MAX_PROOF = 65536
RELATIVE_SCRIPT = 'tools/ci/native-browser-profile/collector/root_launcher.py'
REF = 'refs/heads/diag/browser-native-profile-20261202'


def require(ok):
    if not ok:
        raise ValueError('root-proof-rejected')


def shape(value, keys):
    require(type(value) is dict and set(value) == set(keys))


def number(value):
    require(type(value) is int and 0 < value <= 2147483647)
    return value


def ticks(value):
    require(type(value) is str and re.fullmatch('[0-9]{1,24}', value) is not None)
    return value


def absolute(value):
    require(type(value) is str and 0 < len(value) <= 4096 and value.startswith('/') and chr(0) not in value)
    require(all(part not in ('', '.', '..') for part in value.split('/')[1:]))
    return value


def read_bounded(path, cap):
    with open(path, 'rb') as source:
        data = source.read(cap + 1)
    require(len(data) <= cap)
    return data


def no_duplicate_keys(pairs):
    result = {}
    for key, value in pairs:
        require(key not in result)
        result[key] = value
    return result


def parse_proof(data):
    require(type(data) is bytes and len(data) <= MAX_PROOF)
    return json.loads(data, object_pairs_hook=no_duplicate_keys)


def trusted_perf(path, info=os.lstat, canonical=os.path.realpath):
    absolute(path)
    require(canonical(path) == path and (path.startswith('/usr/lib/linux-tools/') or path.startswith('/usr/lib/linux-tools-')) and os.path.basename(path) == 'perf')
    leaf = info(path)
    require(stat.S_ISREG(leaf.st_mode) and leaf.st_uid == 0 and not leaf.st_mode & 0o022 and leaf.st_mode & 0o111)
    parent = os.path.dirname(path)
    while True:
        entry = info(parent)
        require(stat.S_ISDIR(entry.st_mode) and entry.st_uid == 0 and not entry.st_mode & 0o022)
        if parent == '/':
            break
        parent = os.path.dirname(parent)
    return path


def private_directory(path, uid):
    """Pin each directory component without following symlinks; cwd binds output."""
    absolute(path)
    flags = os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW | os.O_CLOEXEC
    fd = os.open('/', flags)
    try:
        for part in path.split('/')[1:]:
            child = os.open(part, flags, dir_fd=fd)
            os.close(fd)
            fd = child
        entry = os.fstat(fd)
        require(stat.S_ISDIR(entry.st_mode) and entry.st_uid == uid and stat.S_IMODE(entry.st_mode) == 0o700)
        require(not os.listdir(fd))  # Fresh spool: no existing/symlink output to follow.
        return fd
    except BaseException:
        os.close(fd)
        raise


def process_snapshot(expected, uid, namespace, read=read_bounded, link=os.readlink):
    pid = number(expected['pid'])
    text = read('/proc/' + str(pid) + '/stat', 4096).decode('utf8')
    end = text.rfind(')')
    require(end > 0 and text.split(' ', 1)[0] == str(pid))
    fields = text[end + 2:].split()
    require(len(fields) >= 20 and fields[19] == expected['startTicks'] and int(fields[1]) == expected['ppid'])
    status = read('/proc/' + str(pid) + '/status', 16384).decode('utf8')
    rows = [line for line in status.splitlines() if line.startswith('Uid:')]
    require(len(rows) == 1 and rows[0][4:].split() == [str(uid)] * 4)
    require(link('/proc/' + str(pid) + '/exe') == expected['executable'])
    require(link('/proc/' + str(pid) + '/ns/mnt') == namespace)


def record_arguments(perf, pid):
    return [perf, 'record', '-e', 'cpu-clock:u', '-F', '49', '--call-graph', 'fp', '--no-inherit', '--clockid', 'mono', '--timestamp', '--no-buildid-cache', '-m', '256', '--switch-output=8M', '--switch-max-files=2', '-o', 'gpu.perf.data', '-p', str(pid)]


def run(proof, environment, *, euid=os.geteuid, read=read_bounded, link=os.readlink,
        info=os.lstat, canonical=os.path.realpath, open_private=private_directory,
        chdir=os.fchdir, close=os.close, exec_perf=os.execve, script_path=__file__):
    require(euid() == 0)
    sudo_uid = environment.get('SUDO_UID', '')
    require(re.fullmatch('[0-9]{1,10}', sudo_uid) is not None)
    uid = number(int(sudo_uid))  # Bind to sudo's true invoking non-root user.
    shape(proof, ['version', 'context', 'perf', 'privateRoot', 'browser', 'gpu', 'ancestry', 'namespace'])
    require(type(proof['version']) is int and proof['version'] == 1)
    context = proof['context']
    shape(context, ['ci', 'repository', 'ref', 'workspace', 'runnerTemp', 'sourceSha', 'launcherSha256'])
    require(context['ci'] is True and context['repository'] == 'ikihiki/Lumyte' and context['ref'] == REF)
    workspace, temp = absolute(context['workspace']), absolute(context['runnerTemp'])
    require(type(context['sourceSha']) is str and re.fullmatch('[a-f0-9]{40}', context['sourceSha']) is not None)
    require(type(context['launcherSha256']) is str and re.fullmatch('[a-f0-9]{64}', context['launcherSha256']) is not None)
    script = os.path.abspath(script_path)
    require(script == workspace + '/' + RELATIVE_SCRIPT and canonical(script) == script)
    own = info(script)
    require(stat.S_ISREG(own.st_mode) and own.st_uid in (0, uid) and not own.st_mode & 0o022)
    require(hashlib.sha256(read(script, MAX_PROOF)).hexdigest() == context['launcherSha256'])
    perf = trusted_perf(proof['perf'], info, canonical)
    browser, gpu = proof['browser'], proof['gpu']
    shape(browser, ['pid', 'startTicks', 'executable'])
    shape(gpu, ['pid', 'startTicks', 'uid', 'executable', 'type'])
    number(browser['pid']); number(gpu['pid']); ticks(browser['startTicks']); ticks(gpu['startTicks'])
    require(gpu['uid'] == uid and type(gpu['uid']) is int and gpu['type'] == 'gpu-process')
    exe = absolute(browser['executable'])
    require(exe == gpu['executable'] and os.path.basename(exe) == 'chrome' and not exe.endswith(' (deleted)'))
    namespace = proof['namespace']
    require(type(namespace) is str and re.fullmatch(r'mnt:\[[0-9]{1,20}\]', namespace) is not None)
    require(link('/proc/self/ns/mnt') == namespace)
    chain = proof['ancestry']
    require(type(chain) is list and 2 <= len(chain) <= 32)
    seen = set()
    for index, item in enumerate(chain):
        shape(item, ['pid', 'ppid', 'startTicks', 'executable'])
        number(item['pid']); number(item['ppid']); ticks(item['startTicks'])
        require(item['pid'] not in seen and item['executable'] == exe)
        seen.add(item['pid'])
        if index:
            require(item['ppid'] == chain[index - 1]['pid'])
    require(chain[0]['pid'] == browser['pid'] and chain[0]['startTicks'] == browser['startTicks'])
    require(chain[-1]['pid'] == gpu['pid'] and chain[-1]['startTicks'] == gpu['startTicks'])
    root = absolute(proof['privateRoot'])
    require(os.path.dirname(root) == temp and re.fullmatch('lumyte-private-native-[A-Za-z0-9_-]{1,100}', os.path.basename(root)) is not None)
    fd = open_private(root, uid)
    try:
        chdir(fd)  # A pinned private cwd, not a user-selected arbitrary output file.
        for item in chain:
            process_snapshot(item, uid, namespace, read, link)
        cmdline = read('/proc/' + str(gpu['pid']) + '/cmdline', 16384)
        require(re.search(rb'(?:^|[\x00\s])--type=gpu-process(?=[\x00\s]|$)', cmdline) is not None)
        # Last synchronous checks, then exec; an unavoidable numeric-PID race remains.
        process_snapshot(chain[0], uid, namespace, read, link)
        process_snapshot(chain[-1], uid, namespace, read, link)
        exec_perf(perf, record_arguments(perf, gpu['pid']), {'PATH': '/usr/sbin:/usr/bin:/sbin:/bin', 'LC_ALL': 'C', 'LANG': 'C', 'DEBUGINFOD_URLS': ''})
        return 0  # Only an injected test executor returns.
    finally:
        close(fd)


def main():
    try:
        require(len(sys.argv) == 1)
        return run(parse_proof(sys.stdin.buffer.read(MAX_PROOF + 1)), os.environ)
    except Exception:
        return 78  # Fixed denial; never print private proc/proof/exception data.


if __name__ == '__main__':
    raise SystemExit(main())
