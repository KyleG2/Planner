"""Exercise schema-only extraction on an existing synthetic LocalDB fixture; retain outputs."""
import hashlib
import os
import re
import subprocess
import sys
import uuid
import zipfile
from pathlib import Path

root = Path(__file__).resolve().parents[1]
database = sys.argv[1] if len(sys.argv) == 2 else 'Planner_Acceptance_20261203_143457_DemoTest'
if not re.fullmatch(r'Planner_Acceptance_\d{8}_\d{6}_DemoTest', database):
    raise SystemExit('Only a synthetic LocalDB acceptance fixture is allowed.')
program = root / 'tools/Planner.SchemaSnapshot/bin/Release/net10.0/Planner.SchemaSnapshot.dll'
directory = root / 'tmp' / ('schema-snapshot-test-' + uuid.uuid4().hex)
directory.mkdir(mode=0o700, parents=True, exist_ok=False)
output = directory / 'fixture.dacpac'
environment = dict(os.environ, PLANNER_DATABASE=database,
                   PLANNER_ADMIN_CONNECTION=r'Server=(localdb)\MSSQLLocalDB;Integrated Security=true;Encrypt=False')

def run(path, env):
    return subprocess.run(['dotnet', str(program), str(path)], env=env, capture_output=True, text=True)

result = run(output, environment)
if result.returncode:
    raise SystemExit('Extraction failed: ' + result.stderr)
with zipfile.ZipFile(output) as archive:
    assert set(archive.namelist()) == {'model.xml', 'DacMetadata.xml', '[Content_Types].xml', 'Origin.xml'}, 'Unexpected DACPAC contents'
digest = hashlib.sha256(output.read_bytes()).hexdigest()
assert run(output, environment).returncode != 0, 'Existing snapshot was accepted for overwrite'
assert hashlib.sha256(output.read_bytes()).hexdigest() == digest, 'Existing snapshot changed'
unsafe_env = dict(environment, PLANNER_DATABASE='PlannerDb',
                  PLANNER_ADMIN_CONNECTION='Server=remote.example;User ID=x;Password=not-a-secret;Encrypt=True')
unsafe = directory / 'rejected.dacpac'
assert run(unsafe, unsafe_env).returncode != 0 and not unsafe.exists(), 'Remote connection was accepted'
print('Schema-only archive, no-overwrite and connection-boundary checks passed.')
print('Synthetic output retained at:', directory)
