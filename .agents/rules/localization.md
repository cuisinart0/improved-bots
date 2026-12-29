---
trigger: model_decision
description: "Adding or modifying user-facing UI text, strings, or localization XML files across all 13 Barotrauma languages."
---
# Localization

- All user-facing text must be localized via Barotrauma `<infotexts>` XML files under `ContentPackageBuilder\Content\Texts\` for all 13 official Barotrauma languages (`English`, `BrazilianPortuguese`, `CastilianSpanish`, `French`, `German`, `Japanese`, `Korean`, `LatinamericanSpanish`, `Polish`, `Russian`, `SimplifiedChinese`, `TraditionalChinese`, `Turkish`).
- Register localization files in `ContentPackageBuilder\filelist.xml` and retrieve strings through `Localization` / `TextManager`.
