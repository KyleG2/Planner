#!/usr/bin/env python3
"""Configure a Gmail app password interactively; never echo or overwrite it."""
import getpass
import json
import os
import re
import sys
from pathlib import Path
from monitor_mail import CONFIG, EMAIL, send_test


def main():
    if os.geteuid() != 0 or not sys.stdin.isatty(): raise ValueError('Use sudo in an interactive terminal.')
    directory = CONFIG.parent
    if directory.is_symlink() or not directory.is_dir() or directory.stat().st_uid != 0 or directory.stat().st_mode & 0o077:
        raise ValueError('Mail configuration directory is not private.')
    if os.path.lexists(CONFIG): raise ValueError('Mail configuration already exists; do not overwrite it.')
    sender = input('Gmail sending address: ').strip()
    recipient = input('Alert recipient email address: ').strip()
    if not EMAIL.fullmatch(sender) or not EMAIL.fullmatch(recipient): raise ValueError('Invalid email address.')
    password = getpass.getpass('Google app password (input hidden): ').replace(' ', '')
    if not re.fullmatch('[A-Za-z0-9]{16}', password): raise ValueError('Expected a 16-character Google app password.')
    fd = os.open(CONFIG, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w') as output:
        json.dump({'sender': sender, 'recipient': recipient, 'appPassword': password}, output)
        output.flush(); os.fsync(output.fileno())
    print('Private mail configuration saved. Sending a test message...')
    try:
        send_test()
    except Exception as error:
        print('Test delivery failed (' + type(error).__name__ + '). Configuration was retained for investigation.')
        return 1
    print('Test message accepted by Gmail. Please check the recipient inbox and spam folder.')
    return 0


if __name__ == '__main__':
    try: sys.exit(main())
    except (OSError, ValueError) as error:
        print('Configuration failed: ' + str(error), file=sys.stderr); sys.exit(1)
