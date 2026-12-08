"""Create a review-only personal upgrade candidate from the pinned copy rehearsal."""
import argparse
import hashlib
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PINNED_COPY = '85662c45c6cb2b5698a3a089d93d69c53ce4aadd6b0d49ba669d6cb2374acf18'
COPY_HEADER = '-- REHEARSAL ONLY. THIS SCRIPT REFUSES THE LIVE PERSONAL DATABASE.'
CANDIDATE_HEADER = '-- REVIEW CANDIDATE ONLY. DO NOT RUN WITHOUT A REVIEWED UPGRADE AND RECOVERY PLAN.'
COPY_GUARD = """IF DB_NAME()<>N'Planner_Rehearsal_20261207_184500_DemoTest'
 AND DB_NAME() NOT LIKE N'Planner[_]Rehearsal[_]20[0-9][0-9][0-9][0-9][0-9][0-9][_][0-9][0-9][0-9][0-9][0-9][0-9][_]CopyTest'
    THROW 51000,'Unexpected target database.',1;"""
CANDIDATE_GUARD = """IF DB_NAME()<>N'PlannerDb'
    THROW 51000,'Unexpected target database.',1;"""


def candidate_from_copy(copy_bytes):
    if hashlib.sha256(copy_bytes).hexdigest() != PINNED_COPY:
        raise ValueError('The copy-only migration differs from the reviewed rehearsal.')
    source = copy_bytes.decode('utf-8')
    if source.count(COPY_HEADER) != 1 or source.count(COPY_GUARD) != 1:
        raise ValueError('The reviewed rehearsal boundary is missing or ambiguous.')
    candidate = source.replace(COPY_HEADER, CANDIDATE_HEADER, 1).replace(COPY_GUARD, CANDIDATE_GUARD, 1)
    return candidate.encode('utf-8')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    output = args.output.resolve()
    if not output.is_relative_to((ROOT / 'tmp').resolve()):
        raise ValueError('The candidate must be created in the ignored tmp directory.')
    copy_path = output.with_name(output.name + '.copy-only-source.sql')
    if output.exists() or output.is_symlink() or copy_path.exists() or copy_path.is_symlink():
        raise ValueError('A candidate or source file already exists; nothing was overwritten.')
    subprocess.run([sys.executable, str(ROOT / 'PlannerDb/Scripts/BuildPersonalRehearsal.py'),
                    '--output', str(copy_path)], check=True, stdout=subprocess.PIPE, timeout=60)
    candidate = candidate_from_copy(copy_path.read_bytes())
    with output.open('xb') as stream:
        stream.write(candidate)
    print('Review candidate written:', output)
    print('Candidate SHA-256:', hashlib.sha256(candidate).hexdigest())
    print('Copy-only source retained:', copy_path)
    print('No database or service was changed.')


if __name__ == '__main__':
    try:
        main()
    except (OSError, ValueError, subprocess.SubprocessError) as error:
        print(str(error) if isinstance(error, ValueError) else 'Candidate generation failed; retain all files.', file=sys.stderr)
        sys.exit(1)
