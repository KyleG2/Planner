"""Verify the public proxy transformation with fictional credentials."""
import importlib.util
import sys
import types
import unittest
from pathlib import Path

sys.modules.setdefault('fcntl', types.ModuleType('fcntl'))
ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('public_proxy_test', ROOT / 'deploy/demo/publish_integrated.py')
module = importlib.util.module_from_spec(spec); spec.loader.exec_module(module)


class PublicProxyTests(unittest.TestCase):
    def setUp(self):
        template = (ROOT / 'deploy/demo/Caddyfile.integrated.example').read_bytes().replace(b'\r\n', b'\n')
        template = template.replace(b'PUBLIC_IPV4', b'51.68.213.0')
        template = template.replace(b'REVIEW_PASSWORD_HASH', b'$2a$12$' + b'a' * 53)
        self.config = template.replace(b'demo.kylesplanner.co.uk {\n    bind 51.68.213.0\n',
            b'demo.kylesplanner.co.uk {\n    bind 51.68.213.0\n    request_body {\n        max_size 2097152\n    }\n')

    def test_removes_both_review_gates_and_keeps_both_routes_and_demo_limit(self):
        result = module.public_config(self.config)
        self.assertNotIn(b'basic_auth', result)
        self.assertIn(b'reverse_proxy 127.0.0.1:5080', result)
        self.assertIn(b'reverse_proxy 127.0.0.1:5081', result)
        self.assertIn(b'max_size 2097152', result)
        self.assertIn(b'max_size 16384', result)
        self.assertIn(b'https://demo.kylesplanner.co.uk{uri}', result)

    def test_missing_demo_limit_or_gate_fails_closed(self):
        with self.assertRaises(ValueError): module.public_config(self.config.replace(b'max_size 2097152', b'max_size 3'))
        with self.assertRaises(ValueError): module.public_config(self.config.replace(b'basic_auth', b'other_auth', 1))


if __name__ == '__main__': unittest.main()
