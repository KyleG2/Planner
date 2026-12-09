"""A reviewed-building-block adapter for exact, verified encrypted archive cleanup.

This module has no CLI or scheduler. It is intentionally not installed or enabled.
An authorised caller must use the retention approval gate, hold the Planner backup
lock, refresh the inventory and independently enforce the approved cleanup scope.
"""
import hashlib
import json
import os
import re
import subprocess
import threading
from pathlib import Path

from retention_inventory import NAME, PROTECTED, private_file

SHA = re.compile(r'^[a-f0-9]{64}$')
RETAINED = re.compile(r'^planner-retained-20\d{6}T\d{6}Z-[a-f0-9]{12}\.tar\.age$')


class ArchiveAdapter:
    """Verify exact receipt-backed files and delete one named archive at a time."""
    def __init__(self, base, config, remote, *, command=('/usr/bin/rclone',), timeout=1200):
        self.base, self.config, self.remote = Path(base), Path(config), remote
        self.command, self.timeout = tuple(command), timeout
        if (self.base.is_symlink() or not self.base.is_dir() or not private_file(self.config)
                or not self.command or not isinstance(remote, str)
                or not re.fullmatch(r'[A-Za-z0-9_-]+:[A-Za-z0-9_./-]+', remote)
                or '..' in remote.split(':', 1)[1].split('/')):
            raise ValueError('Untrusted backup base, configuration or destination.')
        info = self.base.stat()
        if os.name != 'nt' and (info.st_uid != 0 or info.st_mode & 0o077):
            raise ValueError('Backup base is not private.')

    def _receipt(self, name):
        if not isinstance(name, str) or not NAME.fullmatch(name) or not RETAINED.fullmatch(name):
            raise ValueError('Archive is legacy or invalid.')
        directory = self.base / name.removesuffix('.tar.age')
        if directory.is_symlink() or not directory.is_dir(): raise ValueError('Backup directory is unavailable.')
        info = directory.stat()
        if os.name != 'nt' and (info.st_uid != 0 or info.st_mode & 0o077): raise ValueError('Backup directory is not private.')
        receipt = directory / 'receipt.json'
        if not private_file(receipt): raise ValueError('Verification receipt is unavailable.')
        data = json.loads(receipt.read_text())
        if (data.get('archive') != name or not isinstance(data.get('archiveSha256'), str)
                or not SHA.fullmatch(data['archiveSha256']) or not isinstance(data.get('databaseSha256'), str)
                or not SHA.fullmatch(data['databaseSha256']) or not isinstance(data.get('schema'), str)
                or not SHA.fullmatch(data['schema'])):
            raise ValueError('Verification receipt is invalid.')
        return directory, data['archiveSha256']

    def verify_local(self, name):
        directory, expected = self._receipt(name)
        archive = directory / name
        if not private_file(archive): return False
        with archive.open('rb') as stream: return hashlib.file_digest(stream, 'sha256').hexdigest() == expected

    def verify_remote(self, name):
        _, expected = self._receipt(name)
        args = [*self.command, 'cat', '--config', str(self.config), '--', self.remote.rstrip('/') + '/' + name]
        process = subprocess.Popen(args, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL)
        digest = hashlib.sha256(); errors = []; lengths = []
        def read():
            try:
                size = 0
                while chunk := process.stdout.read(1024 * 1024): digest.update(chunk); size += len(chunk)
                lengths.append(size)
            except (OSError, ValueError) as error: errors.append(error)
        worker = threading.Thread(target=read, daemon=True); worker.start()
        try:
            status = process.wait(timeout=self.timeout)
            worker.join(timeout=10)
            if worker.is_alive() or errors or status != 0 or not lengths or lengths[0] == 0: return False
            return digest.hexdigest() == expected
        except subprocess.TimeoutExpired:
            process.kill(); process.wait(); worker.join(timeout=10)
            return False
        finally:
            if process.stdout: process.stdout.close()

    def delete(self, name, location):
        """Remove one reverified archive; receipts, backups and database files remain."""
        if name in PROTECTED: raise ValueError('Archive is protected.')
        directory, _ = self._receipt(name)
        if location == 'local':
            if not self.verify_remote(name) or not self.verify_local(name): raise ValueError('Archive verification failed.')
            (directory / name).unlink()
        elif location == 'remote':
            if not self.verify_remote(name): raise ValueError('Remote archive verification failed.')
            args = [*self.command, 'deletefile', '--config', str(self.config), '--', self.remote.rstrip('/') + '/' + name]
            subprocess.run(args, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=self.timeout, check=True)
        else:
            raise ValueError('Unknown archive location.')
