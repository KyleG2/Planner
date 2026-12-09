#!/usr/bin/env python3
"""Stage a protected two-host Caddy proposal; do not reload or edit live routing."""
import hashlib
import os
import re
import subprocess
from pathlib import Path

CURRENT = Path('/etc/caddy/Caddyfile')
TEMPLATE = Path('/opt/planner-demo/current/ops/Caddyfile.integrated.example')
PREVIEW = Path('/etc/planner-demo/login-preview')


def main():
    if os.geteuid() != 0:
        raise ValueError('Run as root.')
    if PREVIEW.is_symlink() or not PREVIEW.is_dir() or PREVIEW.stat().st_uid != 0 or PREVIEW.stat().st_mode & 0o077:
        raise ValueError('The login preview directory is not private.')
    for path in (CURRENT, TEMPLATE):
        if path.is_symlink() or not path.is_file() or path.stat().st_uid != 0 or path.stat().st_mode & 0o022:
            raise ValueError('A proxy source is missing, linked or writable by others.')
    old = CURRENT.read_text()
    blocks = re.findall(r'(?m)^\s*basic_auth\s*\{\s*\n\s*([A-Za-z0-9_-]+)\s+(\$2[aby]\$[0-9]{2}\$[./A-Za-z0-9]{53})\s*\n\s*\}', old)
    if len(blocks) != 1 or 'reverse_proxy 127.0.0.1:5081' not in old:
        raise ValueError('The current protected proxy differs from the reviewed configuration.')
    name, password_hash = blocks[0]
    template = TEMPLATE.read_text()
    if (template.count('reviewer REVIEW_PASSWORD_HASH') != 2 or template.count('bind PUBLIC_IPV4') != 4
            or 'reverse_proxy 127.0.0.1:5080' not in template or 'reverse_proxy 127.0.0.1:5081' not in template):
        raise ValueError('The reviewed proxy template is unexpected.')
    proposed = template.replace('reviewer REVIEW_PASSWORD_HASH', name + ' ' + password_hash).replace('bind PUBLIC_IPV4', 'bind 51.68.213.0')
    target = PREVIEW / 'Caddyfile.proposed'
    flags = os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW
    with os.fdopen(os.open(target, flags, 0o600), 'w') as stream:
        stream.write(proposed)
    result = subprocess.run(['/usr/bin/caddy', 'validate', '--config', str(target), '--adapter', 'caddyfile'],
                            stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=60)
    if result.returncode:
        raise ValueError('The proposed Caddy configuration did not validate; it was retained for review.')
    print('Protected login/demo proxy proposal validated; live routing is unchanged.')
    print('Original proxy SHA-256:', hashlib.sha256(old.encode()).hexdigest())
    print('Proposal SHA-256:', hashlib.sha256(proposed.encode()).hexdigest())


if __name__ == '__main__':
    try:
        main()
    except (OSError, ValueError, subprocess.TimeoutExpired) as error:
        print(str(error) if isinstance(error, ValueError) else 'Proxy preparation failed; retained files need inspection.')
        raise SystemExit(1)
