"""Validate a partial Doctor ko.override.csv without writing to the game or the CSV."""
import argparse
from collections import Counter
import csv
from pathlib import Path
import re
import sys


def reference(path):
    with path.open(encoding='utf-8-sig', newline='') as source:
        return dict(csv.reader(source, strict=True))


def fields(text):
    # Match Texts.CompatibleFields, including repeated fields and numeric formats.
    return Counter(re.findall(r'\{[^{}]*\}|[{}]', text))


def validate(path, english):
    try:
        lines = path.read_text(encoding='utf-8-sig').splitlines()
    except UnicodeError:
        return 0, ['UTF-8로 저장해 주세요. / Save as UTF-8.']
    seen, errors = set(), []
    count = 0
    for number, line in enumerate(lines, 1):
        if not line.strip():
            continue
        key, comma, raw = line.partition(',')
        label = f'{number} [{key[:72]}]'
        if not comma or (key not in english and key != 'doctor_language'):
            errors.append(f'{label} 키를 확인하세요. / Expected an existing key and comma.')
            continue
        if key in seen:
            errors.append(f'{label} 중복 키 / Duplicate key.')
            continue
        seen.add(key)
        # One physical row. The game's reader splits on the first comma, so never
        # unquote the key or let a quoted field absorb part of the next record.
        if raw.startswith('"'):
            try:
                value, = next(csv.reader([raw], strict=True))
            except (csv.Error, ValueError):
                errors.append(f'{label} 따옴표 또는 열 개수 오류 / Invalid quotes or extra column.')
                continue
        else:
            value = raw
        if key == 'doctor_language':
            if value.strip().lower() not in ('auto', 'ko'):
                errors.append(f'{label} 가능한 설정 / Choose ko or auto.')
            continue
        if not value.strip() or '"' in value or '\0' in value:
            errors.append(f'{label} 빈칸이나 따옴표를 확인하세요. / Empty text or unsafe quote. Use “ ”.')
        elif fields(value) != fields(english[key]):
            expected = ' '.join(fields(english[key]).elements()) or '—'
            errors.append(f'{label} 필요한 서식 / Expected fields: {expected}')
        else:
            count += 1
    if not seen and not errors:
        errors.append('번역이 없습니다. / No translations.')
    return count, errors


def default_reference():
    here = Path(__file__).resolve().parent
    bundled = here / 'reference' / 'en.csv'
    return bundled if bundled.is_file() else here.parent / 'packaging' / 'Localization' / 'en.csv'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('file', type=Path, nargs='?', default=Path('ko.override.csv'))
    parser.add_argument('--english', type=Path, default=default_reference())
    args = parser.parse_args()
    try:
        english = reference(args.english)
        if not english:
            raise ValueError('Missing English keys.')
        count, errors = validate(args.file, english)
    except (OSError, ValueError, csv.Error) as problem:
        print(problem, file=sys.stderr)
        return 2
    for error in errors:
        print(error, file=sys.stderr)
    print(f'유효한 번역 {count}개 / {count} valid rows, {len(errors)} errors, {len(english)} known keys.')
    return 1 if errors else 0


if __name__ == '__main__':
    sys.exit(main())
