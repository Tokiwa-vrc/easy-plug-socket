# Third Party Notices

## Penetration Contact System (PCS)

`Editor/Setup/EPSPresets.cs` にあるアバターごとのソケットの位置（33 体分）と、骨の位置から位置を推定する計算式は、
Penetration Contact System の `PCSConfigurator.cs` に由来します。そのファイルは MIT ライセンスです。

PCS の音声ファイル・プレハブ・アニメーションは含みません。

```
MIT License (MIT)

Copyright © 2023, Dismay Custom

Permission is hereby granted, free of charge, to any person obtaining a copy of this
software and associated documentation files (the "Software"), to deal in the Software
without restriction, including without limitation the rights to use, copy, modify, merge,
publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to
whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or
substantial portions of the Software.
```

## 音声ファイル（`Audio/`）

`Audio/` の音声ファイルは、Kuchiko さんの効果音パック「BDSM Gear & Bodily Fluids SFX Pack 01」
（https://kuchiko.itch.io/bdsmsfx）の録音から、「1 回分の音」を切り出し、前後をなめらかにつなぎ、音量をそろえたものです。
どのファイルが、どの録音のどの部分から作られたかは `Documentation~/音の割り当て.md` にあります。

- 元の録音のファイル名：`HandJob_Wet_01`〜`05`、`Pussy_Wet`、`Pussy_SquishyWet`、`Pussy_WetAiry`、`Suck_01`、`Suck_02`、`Sucking_Wet`
- 作者：Kuchiko
- 利用条件（配布ページの記載。2026-11-28 に確認）：商用を含めて、どんな用途にも自由に使えます。クレジットは必須ではありません。
  ただし、そのままの形での再販売はしないこと（"don't re-sell these as-is"）、自分の何か（映像や音）を加えて使うこと、が求められています。
- これらの音声ファイルは **MIT ライセンスの対象ではありません**。上の条件に従います。
  EPS をそのまま、または改変して再配布するときも、音声ファイルを単体で、またはそのままの形で販売することはできません。
- 音声ファイルを外して配りたいときは、`Audio/` を消し、`SoundSets/` の各セットを空にしてください（音のレイヤーは作られなくなります）。

## ロゴとアイコン（`Images/`・`Documentation~/Images/`）

Easy Plug Socket のロゴとアイコンは、Deep Blue のものです。MIT ライセンスの対象ではありません。
このパッケージをそのまま再配布するときは、入れたままでかまいません。
改変したものを配るときは、公式の版と区別できるように、別のロゴ・別の名前にしてください。

## VRCFury / SPS

VRCFury・SPS のコードは含みません。VRChat の中で SPS と連動できるように、Contact のタグの名前と、
ワールドスケールへの符号化の取り決めだけを合わせています。

## VRChat SDK

シェーダーの `_VRChatContact_Transforms_*` と `_VRChatContact_Data_*` は、VRChat SDK の Material Contacts が書き込む配列です。
配列の並びは VRChat の公開資料（https://creators.vrchat.com/common-components/contacts/）に従っています。
