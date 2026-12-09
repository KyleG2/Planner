"""Send Planner status alerts through Gmail without logging credentials."""
import datetime as dt
from email.message import EmailMessage
import hashlib
import json
import os
import re
import smtplib
import ssl
import stat
from pathlib import Path

CONFIG = Path('/etc/planner-monitor/mail.json')
STATE = Path('/var/lib/planner-monitor/last-alert.json')
EMAIL = re.compile(r'^[A-Za-z0-9.!#$%&\x27*+/=?^_`{|}~-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}$')


def _load_config(path):
    if path.is_symlink() or not path.is_file(): raise ValueError('Mail configuration is unavailable.')
    info = path.stat()
    if os.name != 'nt' and (info.st_uid != 0 or stat.S_IMODE(info.st_mode) & 0o077):
        raise ValueError('Mail configuration is not private.')
    config = json.loads(path.read_text())
    if (not isinstance(config, dict) or set(config) != {'sender', 'recipient', 'appPassword'}
            or not all(isinstance(config[k], str) and EMAIL.fullmatch(config[k]) for k in ('sender', 'recipient'))
            or not isinstance(config['appPassword'], str) or not re.fullmatch('[A-Za-z0-9]{16}', config['appPassword'])):
        raise ValueError('Mail configuration is invalid.')
    return config


def _send(config, subject, body, smtp_factory=smtplib.SMTP):
    message = EmailMessage()
    message['From'], message['To'], message['Subject'] = config['sender'], config['recipient'], subject
    message.set_content(body)
    with smtp_factory('smtp.gmail.com', 587, timeout=15) as smtp:
        smtp.ehlo(); smtp.starttls(context=ssl.create_default_context()); smtp.ehlo()
        smtp.login(config['sender'], config['appPassword'])
        smtp.send_message(message)


def _write_state(state_path, state):
    if state_path.parent.is_symlink() or not state_path.parent.is_dir(): raise ValueError('Alert state directory is unavailable.')
    info = state_path.parent.stat()
    if os.name != 'nt' and (info.st_uid != 0 or stat.S_IMODE(info.st_mode) & 0o077): raise ValueError('Alert state directory is not private.')
    temp = state_path.with_name('last-alert.' + os.urandom(8).hex() + '.new')
    fd = os.open(temp, os.O_WRONLY | os.O_CREAT | os.O_EXCL | getattr(os, 'O_NOFOLLOW', 0), 0o600)
    with os.fdopen(fd, 'w') as output:
        json.dump(state, output); output.flush(); os.fsync(output.fileno())
    os.replace(temp, state_path)


def recovered(*, state_path=STATE):
    """Permit a fresh alert if an issue recurs after a healthy check."""
    if state_path.is_symlink(): raise ValueError('Alert state is unsafe.')
    if state_path.is_file(): _write_state(state_path, {'fingerprint': '', 'sentAt': dt.datetime.now(dt.timezone.utc).isoformat()})


def notify(result, *, config_path=CONFIG, state_path=STATE, now=None, smtp_factory=smtplib.SMTP):
    """Email new alerts or repeat them after 12 hours; failed sends are retried."""
    now = now or dt.datetime.now(dt.timezone.utc)
    codes = sorted({item['code'] for item in result['alerts']})
    fingerprint = hashlib.sha256('\n'.join(codes).encode()).hexdigest()
    if state_path.is_symlink(): raise ValueError('Alert state is unsafe.')
    if state_path.is_file():
        try:
            previous = json.loads(state_path.read_text())
            sent = dt.datetime.fromisoformat(previous['sentAt'])
            if previous['fingerprint'] == fingerprint and dt.timedelta(0) <= now - sent < dt.timedelta(hours=12): return False
        except (ValueError, KeyError, TypeError, OverflowError):
            pass
    config = _load_config(config_path)
    body = 'Planner needs attention:\n\n' + '\n'.join('- ' + item['message'] for item in result['alerts'])
    body += '\n\nThe app can still be available while a backup or disk check is failing.\n'
    _send(config, 'Planner alert: ' + result['status'], body, smtp_factory=smtp_factory)
    _write_state(state_path, {'fingerprint': fingerprint, 'sentAt': now.isoformat()})
    return True


def send_test(*, config_path=CONFIG, smtp_factory=smtplib.SMTP):
    _send(_load_config(config_path), 'Planner alerts: test',
          'This is a test of Planner backup and disk-space alert delivery.\n', smtp_factory=smtp_factory)
