#!/usr/bin/env python3
"""Stamp a Korean-calendar build date and a three-digit daily successful-build counter."""
from datetime import datetime
import json
from pathlib import Path
import re
import sys
from zoneinfo import ZoneInfo

root = Path(__file__).resolve().parent.parent
state_path = root / 'build-version.json'
version_path = root / 'version.txt'

if sys.argv[1:] == ['prepare']:
    today = datetime.now(ZoneInfo('Asia/Seoul')).strftime('%Y%m%d')
    previous = json.loads(state_path.read_text()) if state_path.exists() else {}
    number = int(previous.get('build', 0)) + 1 if previous.get('date') == today else 1
    if not 1 <= number <= 999:
        raise SystemExit('하루 빌드 번호는 001~999 범위입니다.')
    version = f'{today}_{number:03d}'
    version_path.write_text(version + '\n')
    print(f'CubeGame 버전: {version}')
elif sys.argv[1:] == ['commit']:
    version = version_path.read_text().strip()
    if not re.fullmatch(r'\d{8}_\d{3}', version):
        raise SystemExit('빌드 버전 형식이 올바르지 않습니다.')
    day, number = version.split('_')
    state_path.write_text(json.dumps({'date': day, 'build': int(number)}, indent=2) + '\n')
else:
    raise SystemExit('사용법: build-version.py prepare | commit')
