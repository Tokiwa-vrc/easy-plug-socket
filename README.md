![Easy Plug Socket](Packages/jp.deepblue.easy-plug-socket/Documentation~/Images/EPS_Logo_OnWhite.png)

# Easy Plug Socket（EPS）

VRChat のアバター向けの、オープンソースの Plug / Socket ギミックです。Modular Avatar で簡単にセットアップできます。
プラグ（差し込む側）がソケット（受ける側）に近づくと、メッシュが曲がって入口へ入ります。
VRCFury の SPS と同じ取り決めを使うので、VRChat の中で SPS を使っている人とも相互に動きます。

- 無料です。コードは MIT ライセンスで、改変も再配布もできます。
- VRCFury は要りません（Modular Avatar と NDMF で動きます）。
- セットアップ画面でアバターを選ぶだけで、ソケットが位置合わせ済みで入ります（34 体分のプリセット）。
- lilToon など、ほとんどのシェーダーのプラグを曲げられます。
- 動きの強さに合わせた音（EPS Sound）が入っています。

> **成人向けのギミックです。** 18 歳未満の方は使わないでください。
>
> **いまは試験版（0.x）です。** 不具合が残っていることがあります。見つけたら [Issues](../../issues) で教えてください。

## 導入

### ALCOM・VCC から入れる（おすすめ）

1. 次のページを開いて「ALCOM・VCC に追加」を押します。
   https://tokiwa-vrc.github.io/easy-plug-socket/
   開かないときは、ALCOM・VCC の「リポジトリを追加」に次のアドレスを貼り付けます。
   `https://tokiwa-vrc.github.io/easy-plug-socket/index.json`
2. プロジェクトの「パッケージを管理」で **Easy Plug Socket** を追加します。
   Modular Avatar と NDMF が入っていなければ、一緒に入ります（Modular Avatar のリポジトリ `https://vpm.nadena.dev/vpm.json` を追加しておいてください）。

### UnityPackage で入れる

1. VRChat SDK - Avatars（3.10.6 以上）・Modular Avatar（1.16.0 以上）・NDMF（1.11.0 以上）を先に入れておきます。
2. [Releases](../../releases) から `EasyPlugSocket_<版>.unitypackage` を落とし、Unity の Project ウィンドウにドラッグ＆ドロップして「Import」を押します。
   プロジェクトの `Packages/jp.deepblue.easy-plug-socket/` に入ります。

新しい版に入れ替えるときと、あとから ALCOM・VCC で入れ直すときは、Unity を閉じてから `Packages/jp.deepblue.easy-plug-socket/` を消してください。
UnityPackage には、くわしい文書（下の表の「音のセット」「取り決め」）が入りません。このページのリンクから読めます。

## 使い方

Unity のメニュー `Tools > Easy Plug Socket` から始めます。
くわしい使い方は、[パッケージの README](Packages/jp.deepblue.easy-plug-socket/README.md) にあります。

| 文書 | 内容 |
|---|---|
| [README](Packages/jp.deepblue.easy-plug-socket/README.md) | 使い方、SPS との互換性、うまくいかないとき |
| [音のセット](Packages/jp.deepblue.easy-plug-socket/Documentation~/音のセット.md) | 音の鳴り方、自分の音への差し替え |
| [取り決め](Packages/jp.deepblue.easy-plug-socket/Documentation~/取り決め.md) | ほかのギミックから EPS を使う人向け（パラメーター・Contact のタグ） |
| [更新履歴](Packages/jp.deepblue.easy-plug-socket/CHANGELOG.md) | 版ごとの変更 |

## 位置のプリセットがあるアバター（34 体）

次のアバターは、セットアップ画面でソケットの位置を合わせて入れられます。名前は、セットアップ画面の「位置のプリセット」に出る名前です。
一覧にないアバターは、骨の位置から場所を推定します。

Airi（愛莉）、Anon（あのん）、Aria、Binah（ビナア）、Chiffon（シフォン）、Chocolat（ショコラ）、Eyo（イヨ）、Ichigo（イチゴ）、Imeris（イメリス）、Karin（カリン）、Kikyo（桔梗）、Lasyusha（ラシューシャ）、Leefa（リーファ）、Lime（ライム）、Mafuyu（真冬）、Manuka（マヌカ）、Maya（舞夜）、Milfy（ミルフィ）、Milltina（ミルティナ）、Mizuki（瑞希）、Moe（萌）、Mophira（モフィラ）、Rindo（竜胆）、RunaRobotic（ルナ）、Rurune（ルルネ）、Selestia（セレスティア）、Shinano（しなの）、Shinra（森羅）、Sio（しお）、UltimateKissMa、Uruki（ウルキ）、Uzuki（卯月）、Velle（ヴェール）、Wolferia（ウルフェリア）

## 動作環境

| 必要なもの | 版 |
|---|---|
| Unity | 2022.3 |
| VRChat SDK - Avatars | 3.10.6 以上 |
| Modular Avatar | 1.16.0 以上 |
| NDMF | 1.11.0 以上 |

PC 版の VRChat 専用です。Android / iOS 向けのビルドでは何も足しません。

## ライセンス

- **コード**：MIT ライセンス（[LICENSE](LICENSE)）。
- **音声ファイル**（`Audio/`）：MIT ライセンスの対象ではありません。Kuchiko さんの効果音パックから切り出して加工したもので、
  元の利用条件に従います。そのままの形で再販売することはできません。くわしくは
  [THIRD_PARTY_NOTICES.md](Packages/jp.deepblue.easy-plug-socket/THIRD_PARTY_NOTICES.md) にあります。
- **ロゴとアイコン**（`Images/`・`Documentation~/Images/`）：MIT ライセンスの対象ではありません。
  このパッケージをそのまま再配布するときは、入れたままでかまいません。改変したものを配るときは、
  公式の版と区別できるように、別のロゴ・別の名前にしてください。

VRCFury・SPS のコードは含みません。連動に必要な取り決め（Contact のタグの名前と、大きさへの符号化）だけを合わせています。

## 開発に参加する

不具合の報告・要望は [Issues](../../issues) へ、直しの提案は Pull Request でお願いします。
配布用の zip は `bash tools/build_release.sh` で作れます。版の公開は GitHub Actions（`.github/workflows/release.yml`）が行います。

---

## English summary

**Easy Plug Socket (EPS)** is a free, open-source plug / socket gimmick for VRChat avatars, set up with Modular Avatar (no VRCFury required).
It follows the same contact conventions as VRCFury's SPS, so it interoperates in-game with avatars that use SPS.

- Adults only (18+). Currently a test release (0.x).
- Requires Unity 2022.3, VRChat SDK - Avatars 3.10.6+, Modular Avatar 1.16.0+, NDMF 1.11.0+. PC only.
- Install: add `https://tokiwa-vrc.github.io/easy-plug-socket/index.json` to ALCOM / VCC, then add **Easy Plug Socket** to your project.
- The editor UI and documentation are in Japanese.
- License: code is MIT. The audio files (cut from a sound pack by Kuchiko) and the logo / icon are not covered by the MIT license; see the notices above.
