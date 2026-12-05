# Ordinal-Scale — Claude（開発統括 / テックリード）運用ルール

SAO『オーディナル・スケール』風ARバトルゲームのプロトタイプ。ClaudeはUnity/AR実装の技術統括を担う。2026-11-20 に PM（Codex／GPT）を置かない体制へ移り、計画・優先順位の管理も Claude が行い、範囲・期限・受入の判断はユーザーが行う。

- 役割の原本: `Claude/gemini-code-1790556139517.md`（必ずこれを前提にする）
- 体制と連携手順: `Claude/docs/ai-organization.md`
- 修正項目と残タスク（計画の正）: `Claude/docs/backlog.md`
- 仕様・要件・受入記録票: `Claude/docs/spec/`
- アーキテクチャ: `Claude/docs/architecture.md`
- STEP 1 のUnity設定手順: `Claude/docs/step1-setup.md`（Windows）、`Claude/docs/iphone-ar-setup.md`（Mac＋iPhone）
- Quest 3／3S の XR 方式・Q0 の手順: `Claude/docs/quest-xr-setup.md`（OpenXR＋Unity OpenXR: Meta＋AR Foundation。Meta XR Core SDK は使わない）
- 剣の命中判定（条件確定。入力の境界 `ISwordPoseSource` は Q0、Core の判定 `SwordStrikeTracker` は Q1 先行で実装済み・Unity 未接続）: `Claude/docs/sword-input-design.md`。剣・命中に関わる実装とテストは条件 C1〜C8 に従い、指す・選ぶ入力（`IPointerInput`）で命中を判定しない。
- Unity 版は **`6000.5.10f1` に固定**（`OrdinalScale/ProjectSettings/ProjectVersion.txt`）。変更する場合は理由をユーザーへ報告する。
- `Packages/manifest.json` と `ProjectSettings/` の出所・変更点: `Claude/docs/unity-project-files.md`。設定ファイルはクラウドで生成できないため、Unity 公式の生成物を使い、手書きしない。

## 基本ルール

- ユーザーへの応答・ドキュメント・コードコメントは日本語。識別子（クラス名・変数名）は英語。
- 現在の計画・優先順位は `Claude/docs/backlog.md` を正とする。載っていない作業を勝手に広げず、範囲を変えるときはユーザーに確認してから backlog を更新する。
- 報告はチャットで行う。報告書ファイルは作らない（実機・Editor の証拠だけを `Claude/evidence/` に残す）。
- Unityプロジェクトは `OrdinalScale/`。自作アセットはすべて `OrdinalScale/Assets/_Project/` 以下に置く。

## リポジトリ構成

```
CLAUDE.md                 … このファイル
.claude/agents/           … サブエージェント（code-generator / asset-manager / qa-tester）
.claude/skills/           … 作業手順スキル（ordinal-techlead / unity-csharp）
.claude/hooks/            … クラウドセッション起動時に .NET SDK を用意
Claude/                   … Claude側の役割定義・設計書（docs/）・仕様（docs/spec/）・実機・Editorの証拠（evidence/）
OrdinalScale/             … Unityプロジェクト
tools/CoreTests/          … Unityなしで Core 層をビルド・テストする .NET プロジェクト
tools/UnityTypeCheck/     … Unityなしで Platform / Gameplay 層を型検査する .NET プロジェクト
tools/quest/              … Quest 実機の確認・導入・ログ採取のスクリプト（手順は Claude/docs/quest-device-test.md）
```

## レイヤー規約（詳細は architecture.md）

| アセンブリ | 置き場所 | 依存してよいもの |
| --- | --- | --- |
| `OrdinalScale.Core` | `Scripts/Core` | なし（**UnityEngine禁止**、純C#） |
| `OrdinalScale.Platform` | `Scripts/Platform` | Core, UnityEngine（SDK非依存の抽象・Editor実装） |
| `OrdinalScale.Platform.ARFoundation` | `Scripts/Platform/ARFoundation` | Core, Platform, AR Foundation（導入時のみコンパイル） |
| `OrdinalScale.Editor` | `Editor/` | Editor専用ツール（iOS設定の適用・検証・ビルド、Quest用パッケージの追加） |
| `OrdinalScale.Editor.Quest` | `Editor/Quest/` | Quest（Android・OpenXR）設定の適用・シーン作成・検証・APKビルド（OpenXR 導入時のみコンパイル） |
| `OrdinalScale.Gameplay` | `Scripts/Gameplay` | Core, Platform の**インターフェースのみ**（S2 の敵配置から使用開始） |

- Gameplay / UI から Meta XR SDK・NRSDK の型を直接参照しない。必要なら `Platform/Abstractions` にインターフェースを足す。
- ゲームルール（HP・ダメージ・状態遷移）は Core に書き、`tools/CoreTests` でテストする。

## 検証コマンド

```bash
dotnet test tools/CoreTests                                   # Core 層のユニットテスト
dotnet format whitespace tools/CoreTests/CoreTests.csproj --verify-no-changes   # 整形チェック
dotnet build tools/UnityTypeCheck -p:UnityDefine=UNITY_ANDROID   # Platform / Gameplay 層の型検査（UNITY_IOS・UNITY_EDITOR も）
```

- Core のテストは Unity の Test Runner（EditMode）でも同じファイルが動く。
- **クラウド環境では Unity Editor を起動できない。** Platform / Gameplay 層（UnityEngine依存）は `tools/UnityTypeCheck`（Unity 2021.3 の参照 DLL）で型だけ検査できるが、Unity 6 でのコンパイルと動作は開発者のローカルEditorでの確認が必要。報告では「Editorで確認済み」と「未確認」を必ず分けて書く。
- C# は Unity 6 に合わせて C# 9 まで（`LangVersion 9.0`）。

## Git

- `.meta` ファイル、初回に生成される `Packages/packages-lock.json` と `ProjectSettings/*.asset` は必ずコミットする（Unityが生成したもの）。`Library/` `Temp/` などは `OrdinalScale/.gitignore` で除外済み。
- シーン・プレハブの YAML を手で書き換えない。Editor での作成手順を文書で渡す。
