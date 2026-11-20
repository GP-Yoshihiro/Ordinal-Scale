# AI組織と連携の進め方

## 体制

2026-11-20 に PM（Codex／GPT）を置かない体制へ移った。旧体制の `GPT/` フォルダと PM 宛の報告書（`Claude/reports/`）は削除済みで、中身は git 履歴にのみ残る。

```
                 開発者（ユーザー）
     作業時間・実機・範囲／期限／受入の最終判断を持つ
                        ▲
     実装依頼・判断・    │   チャットでの報告・判断が必要な点の質問
     Editor／実機の結果  ▼
            Claude（開発統括 / テックリード）
     計画と優先順位（Claude/docs/backlog.md）・設計・技術判断・統合
                        │ 委任（.claude/agents/）
     ┌──────────────────┼──────────────────┐
     ▼                  ▼                  ▼
code-generator     asset-manager        qa-tester
C#実装＋Coreテスト  パッケージ/SDK/      レビュー・テスト追加・
                   アセット設定手順      確認チェックリスト
```

| 役割 | 担当 | 成果物 | 置き場所 |
| --- | --- | --- | --- |
| 判断（範囲・期限・受入） | 開発者（ユーザー） | 決定 | チャット → `Claude/docs/backlog.md` に反映 |
| テックリード（計画管理を含む） | Claude | 残タスク・仕様・設計・技術判断・統合 | `Claude/docs/`（`backlog.md`、`spec/`）、証拠は `Claude/evidence/` |
| Code Generation | サブエージェント `code-generator` | C#、テスト | `OrdinalScale/Assets/_Project/` |
| Asset Manager | サブエージェント `asset-manager` | 導入手順・版の調査結果 | `Claude/docs/` |
| QA | サブエージェント `qa-tester` | 判定・指摘・確認手順 | 報告内、`Tests/` |

## 1サイクルの流れ

1. **開発者 → Claude**：作業を依頼する。Claude は `Claude/docs/backlog.md` の優先順位と照らし、範囲外なら着手前に確認する。
2. **Claude**：`ordinal-techlead` スキルの手順でタスクを分解し、必要に応じてサブエージェントへ委任する。
3. **Claude（＋qa-tester）**：自動テストを通し、Editor・実機で開発者が見るべき確認手順を作る。
4. **開発者**：ローカルの Unity Editor・実機で確認手順を実行し、結果（OK / NG・Console のエラー）を Claude に返す。
5. **Claude → 開発者**：チャットで報告し（完了したこと／確認済みと未確認／次の一手／判断が必要な点）、`backlog.md` を更新する。証拠は `Claude/evidence/` に置く。

## 環境で使えるもの・使えないもの

| 項目 | クラウドのClaude | 開発者のPC |
| --- | --- | --- |
| Core層（純C#）のビルド・テスト | ○ `dotnet test tools/CoreTests` | ○ Unity Test Runner |
| Unity依存コードのコンパイル | × | ○ |
| シーン・プレハブ作成 | ×（手順書で渡す） | ○ |
| Quest / ARグラス実機 | × | ○（学校のQuest、購入後のXREAL） |

## 推奨プラグイン（Claude Code）

claude.ai のプラグインカタログから、次を有効化すると専門知識つきのスキルが使える。

| プラグイン | 使いどころ |
| --- | --- |
| **Unity**（Unity Technologies公式） | URP・uGUI/UI Toolkit・3D物理衝突・パッケージ管理・Unity CLI |
| **Meta VR**（Meta公式） | Meta XR Core/Interaction SDK、MRUK（空間認識）、パススルー、XR Simulator、実機デバッグ。Quest実機週の前に有効化推奨 |
| **unity-perf** | ARグラス向け軽量化（STEP 3以降）、ゼロGC、コードレビュー |

## ローカル開発で追加を検討するもの

- **Unity MCP サーバー**（例：Unity公式/コミュニティのMCP連携）：開発者PCのClaude CodeからEditorの操作・Consoleログ取得ができるようになり、「Editor確認待ち」の往復が減る。導入時は `asset-manager` に版と手順を調べさせる。
- **Git LFS**：モデル・テクスチャを入れ始める前に設定する（`.fbx`, `.png`, `.psd`, `.wav` など）。
