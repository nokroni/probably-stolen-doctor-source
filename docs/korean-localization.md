# Doctor 1.3.0 한국어 번역 안내

원하는 문장만 골라 고칠 수 있습니다. 번역 자료에는 사건의 결말과 편지 내용이 들어 있으니 스포일러에 주의하세요.

## 파일 넣기

1. 게임을 종료하고 모드 폴더에서 `Localization/en.csv`와 `Localization/ko.csv`를 찾습니다.
2. 같은 폴더에 `ko.override.csv`를 UTF-8로 저장합니다. 예전에 만든 번역이 있다면 먼저 별도 폴더에 백업하세요. 창작마당 업데이트 때 로컬 파일이 사라질 수 있습니다.
3. 아래 예시처럼 바꾸고 싶은 행만 넣습니다. 첫 줄부터 번역을 쓰고, 열 이름은 넣지 마세요.
4. 게임의 언어 목록에 한국어가 없다면 첫 줄에 `doctor_language,ko`를 넣으세요. 이 모드만 한국어로 표시됩니다. 게임 언어를 그대로 따르려면 이 줄을 지우거나 `doctor_language,auto`로 바꾸세요.
5. 게임을 다시 시작합니다. 침상에서 ‘맥박 짚기’와 수첩 첫 장을 확인해 보세요. 원래 번역으로 돌아가려면 게임을 닫고 덮어쓰기 파일을 폴더 밖으로 옮기세요.

```csv
doctor_language,ko
ui_check_pulse,맥박 짚기
glass_power_off,전원 꺼짐
paper_guide_contents_letterhead,의료실 / 상점 진료소
flow_cost,{0} · 사용액 {1} Cr · 한도 {2} Cr
```

게임은 키마다 `ko.override.csv` → `ko.csv` → `en.csv` 순서로 번역을 찾습니다. 한국어 파일 전체를 교체해도 됩니다. 이 경우 빠진 키는 영어로 표시됩니다. 다른 언어 파일은 그대로 두세요.

## 문장 편집

- 첫 번째 쉼표 앞의 키는 대소문자까지 그대로 둡니다. 문장에 쉼표가 있으면 문장 전체를 큰따옴표로 감쌉니다. 인용은 ‘ ’ 또는 “ ”를 쓰세요. 실제 줄바꿈은 넣지 마세요.
- `{0}`, `{1:0.0}`, `{2:00}` 같은 부분은 숫자가 들어갈 자리입니다. 순서는 바꿔도 되지만 형식과 개수는 지켜 주세요. 비어 있거나 서식이 어긋난 번역은 건너뜁니다.
- `glass_`는 모니터와 제세동기 화면에 쓰입니다. 작은 화면에 맞게 짧게 쓰고 ECG, HR, 단위와 경보 기호를 유지하세요. `flow_`에는 새 침상 메뉴와 안내가 있습니다.
- 문서의 본문과 탭은 주로 `paper_`로 시작합니다. 제목은 아래의 아이템 이름 키를 씁니다. 편지의 기존 대사나 공통 버튼에는 원래 키를 그대로 쓰는 경우도 있습니다. `Books` 폴더의 JSON을 수정할 필요는 없습니다.
- 피임약의 기본 이름과 설명은 게임의 Item 표에서 `item_birth_control_pill_name`, `item_birth_control_pill_flavor`를 읽습니다. 플레이어가 붙인 이름은 유지됩니다. 두 키는 모드 CSV에 추가하지 마세요.

| 문서 | 제목 키 | 본문·탭 키의 접두어 |
| --- | --- | --- |
| 의사가 되는 법 | `guide_doctor_item_name` | `paper_guide_` |
| 잭슨의 쪽지 | `s17_jackson_slip_name` | `paper_jackson_slip_` |
| S-17 야간 병동 일지 | `s17_log_name` | `paper_s17_night_log_` |
| 회복 기록 S-17 | `silva_archive_card_name` | `paper_silva_archive_card_` |
| 실바의 진료 쪽지 | `silva_case_note_name` | `paper_silva_case_note_` |

## 선택 사항 · 파일 검사

번역 도구 폴더에서 다음 명령을 실행하세요. Python 3.9 이상으로 동작하며 별도 패키지는 필요 없습니다. 소스 저장소에서 실행할 때는 스크립트 이름 앞에 `tools/`를 붙입니다.

```powershell
python -X utf8 check_korean_override.py ko.override.csv
```

다른 버전은 끝에 `--english "경로/Localization/en.csv"`를 붙여 같은 버전의 영어 키와 대조하세요. 오류 메시지 맨 앞이 해당 줄 번호입니다. 검사는 파일을 수정하지 않습니다. 글자 잘림과 말투는 게임 화면에서 따로 확인해 주세요.
