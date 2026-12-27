# Doctor · Shop Clinic 1.3.4

[Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3845472417) · [Change notes](https://steamcommunity.com/sharedfiles/filedetails/changelog/3845472417) · [English wiki](https://nokroni.github.io/probably-stolen-doctor-wiki/) · [中文指南](https://nokroni.github.io/probably-stolen-doctor-wiki/zh-cn/)

医生专精 · 店内诊所 1.3.4 的公开源码。这里提供完整的 C# 代码、四种语言的译文和非人物资源。公开版不含人物立绘、患者身体图层、替代图和带人物的场景图。要游玩完整版本，请从上方的 Steam 创意工坊订阅。

This source snapshot matches the Doctor 1.3.4 Workshop release for Probably Stolen. It includes the C# code, localization tables, books, equipment, and sound effects. Character art, substitute bodies, and scenes containing characters are excluded. Use the Workshop link above for the playable mod.

## Rebuild the DLL

Use PowerShell 7 with bundled Roslyn 5.0.0.0 and an installed copy of Probably Stolen. Run this from the repository root.

    pwsh -NoProfile -File tools/build.ps1 -OutputDirectory ../rebuilt-doctor

If your game is outside the default Steam folder, add `-GameDirectory "<game folder>"`. The helper writes `ProbablyStolenDoctor.dll` and `build-info.json` into the build folder. It leaves the game and your saves untouched. The DLL needs the matching Workshop resources to run.

| Release input or output | Reference |
| --- | --- |
| Source revision | `9cffff86cf293a278e38bd1a9911e0c2696d38f5` |
| Workshop DLL SHA-256 | `43c5dd72c47b363f6f702c071dc61b6129a4413a273e9231855249318b2c8350` |
| Game Assembly-CSharp.dll SHA-256 | `ef911b18e4a8e918078a73750544035380c96faf4bac3d828c209fccc89cde59` |

## Translations

The [English, Simplified Chinese, Japanese and Korean tables](packaging/Localization/) include story spoilers. For a partial Korean translation, see the [한국어 번역 안내](docs/korean-localization.md). Validate an override with Python 3.9 or later.

    python -X utf8 tools/check_korean_override.py ko.override.csv

## License and credits

The original code is licensed under the [Mozilla Public License 2.0](LICENSE). See [audio credits](assets/AUDIO-CREDITS.md) for the monitor sample and original effects.
