import datetime as dt
import json
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'deploy'))
import monitor_mail


class FakeSMTP:
    sent = []
    def __init__(self, host, port, timeout):
        assert (host, port) == ('smtp.gmail.com', 587)
    def __enter__(self): return self
    def __exit__(self, *_): pass
    def ehlo(self): pass
    def starttls(self, context): assert context is not None
    def login(self, username, password): assert (username, password) == ('sender@example.com', 'abcdefghijklmnop')
    def send_message(self, message): self.sent.append(message)


class MailTests(unittest.TestCase):
    def test_alerts_deduplicate_retry_after_recovery_and_never_contain_password(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory); config = root / 'config.json'; state = root / 'last-alert.json'
            config.write_text(json.dumps({'sender':'sender@example.com','recipient':'recipient@example.com','appPassword':'abcdefghijklmnop'}))
            config.chmod(0o600)
            result = {'status':'critical','alerts':[{'code':'backup-stale','message':'Backup overdue.'}]}
            now = dt.datetime(2026,12,9,5,tzinfo=dt.timezone.utc)
            FakeSMTP.sent.clear()
            self.assertTrue(monitor_mail.notify(result, config_path=config, state_path=state, now=now, smtp_factory=FakeSMTP))
            self.assertFalse(monitor_mail.notify(result, config_path=config, state_path=state, now=now, smtp_factory=FakeSMTP))
            self.assertEqual(len(FakeSMTP.sent), 1)
            self.assertNotIn('abcdefghijklmnop', str(FakeSMTP.sent[0]))
            monitor_mail.recovered(state_path=state)
            self.assertTrue(monitor_mail.notify(result, config_path=config, state_path=state, now=now, smtp_factory=FakeSMTP))
            self.assertEqual(len(FakeSMTP.sent), 2)

    def test_failed_delivery_does_not_record_success(self):
        class Failed(FakeSMTP):
            def send_message(self, message): raise OSError('fictional failure')
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory); config = root / 'config.json'; state = root / 'last-alert.json'
            config.write_text(json.dumps({'sender':'sender@example.com','recipient':'recipient@example.com','appPassword':'abcdefghijklmnop'}))
            config.chmod(0o600)
            with self.assertRaises(OSError):
                monitor_mail.notify({'status':'critical','alerts':[{'code':'disk','message':'Low'}]}, config_path=config, state_path=state, smtp_factory=Failed)
            self.assertFalse(state.exists())


if __name__ == '__main__': unittest.main()
