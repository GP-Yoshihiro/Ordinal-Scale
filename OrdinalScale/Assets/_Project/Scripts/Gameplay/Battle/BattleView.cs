using OrdinalScale.Gameplay.Rendering;
using System.Collections.Generic;
using UnityEngine;

namespace OrdinalScale.Gameplay.Battle
{
    /// <summary>
    /// 戦闘の最小限の表示（E3：HP の減少が見える）。プレハブやマテリアルのアセットを増やさず、実行時にプリミティブで作る。
    /// - 敵の頭上の HP バー（背景＋緑の残量。現在 HP／最大 HP の割合で左詰めに減る（Q-7））。常にカメラの方を向く。
    /// - プレイヤーの HP 表示（青のバー。Q3）は視界の左下に固定する（F4）。アイコンの円・プレイヤー名・HP の数値を並べる。
    ///   カメラの子にして頭の動きに遅れずに付いてくる。HUD 専用シェーダー（Resources/OrdinalScale/HudOverlay）で、
    ///   近づいた敵の体より常に手前に描く。
    /// - 敵の攻撃の予備動作中、敵の頭上に赤い予告の印（Q3。この間に下がれば避けられる）。
    /// - 決着時の「VICTORY」／「DEFEAT」の文字（敵がいた位置の上）。
    /// どちらもワールド空間に置くので、Editor の Game ビューと Quest のヘッドセット内の両方に出る（Quest では未確認）。
    /// 「終了」「再挑戦」の操作は Q2 では Editor の画面ボタン（BattleController）。Quest のコントローラでの選択は Q4。
    /// </summary>
    public sealed class BattleView : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float barWidth = 0.6f;
        [SerializeField, Min(0.01f)] private float barHeight = 0.06f;
        [Tooltip("体の上端からバーまでの高さ（m）。")]
        [SerializeField, Min(0f)] private float barAboveHead = 0.2f;
        [SerializeField] private Color barBackColor = new Color(0.12f, 0.12f, 0.12f);
        // Q-7：敵の HP は緑。旧名 barFillColor（赤）はシーンに残っていても読まない（名前を変えて既定の緑を効かせる）
        [SerializeField] private Color enemyFillColor = new Color(0.2f, 0.85f, 0.3f);
        [SerializeField] private Color playerFillColor = new Color(0.25f, 0.55f, 1f);
        [SerializeField] private Color warningColor = new Color(1f, 0.15f, 0.1f);
        [SerializeField] private Color victoryColor = new Color(1f, 0.85f, 0.2f);
        [SerializeField] private Color defeatColor = new Color(0.6f, 0.75f, 1f);
        [Tooltip("VICTORY の文字の高さ（床からの m）。")]
        [SerializeField, Min(0.2f)] private float victoryHeight = 1.4f;

        [Header("プレイヤー HP（視界の左下に固定。F4）")]
        [Tooltip("アイコンの円の中心の、カメラから見た位置（m）。x が負で左、y が負で下、z が奥行き。視線の約25°左・約33°下。" +
                 "2026-12-05 の実機確認：左上は見づらい→左下（約18°左・11°下、1m）は中央寄りで敵と重なる→さらに下・大きく（0.7m に寄せて約1.4倍、約25°下）→さらに下（約33°下）。")]
        [SerializeField] private Vector3 playerHudOffset = new Vector3(-0.33f, -0.45f, 0.7f);
        [Tooltip("HUD 全体の倍率（文字・円・バーをまとめて拡大縮小する）。")]
        [SerializeField, Min(0.2f)] private float playerHudScale = 1f;
        [SerializeField, Min(0.05f)] private float playerBarWidth = 0.2f;
        [SerializeField, Min(0.005f)] private float playerBarHeight = 0.025f;
        [Tooltip("アイコンの円の直径（m）。")]
        [SerializeField, Min(0.02f)] private float playerIconDiameter = 0.07f;
        [Tooltip("アイコンの円に貼る画像（未設定なら無地の円）。")]
        [SerializeField] private Texture playerIcon;
        [SerializeField] private string playerName = "PLAYER";
        [SerializeField] private Color playerHudPlateColor = new Color(0.04f, 0.05f, 0.08f);
        [SerializeField] private Color playerIconRingColor = new Color(0.85f, 0.88f, 0.95f);
        [SerializeField] private Color playerIconSlotColor = new Color(0.3f, 0.36f, 0.48f);

        private Transform _barRoot;
        private Transform _fill;
        private Transform _playerRoot;
        private Transform _playerFill;
        private Renderer _playerIconRenderer;
        private TextMesh _playerNameLabel;
        private TextMesh _playerHpLabel;
        // HUD 専用シェーダーで作ったマテリアル（自分で作ったので自分で消す）
        private readonly List<Material> _hudMaterials = new List<Material>();
        private static Shader s_HudShader;
        private static bool s_HudShaderLoaded;
        private Transform _warning;
        private TextMesh _victory;
        private Transform _target;
        private float _targetHeight = 1.6f;
        private float _ratio = 1f;
        private float _playerRatio = 1f;
        private Vector3 _victoryAnchor;
        private Camera _camera;
        // 実機で HP バーが見えないときの切り分け（Q-7）：戦闘開始の2秒後に1回だけ状態をログに出す
        private float _diagnoseAt = -1f;

        private void Awake()
        {
            _camera = Camera.main;
            _barRoot = new GameObject("EnemyHealthBar").transform;
            _barRoot.SetParent(transform, false);
            CreateQuad("Back", _barRoot, barBackColor, new Vector3(barWidth, barHeight, 0.005f), Vector3.zero);
            _fill = CreateQuad("Fill", _barRoot, enemyFillColor, new Vector3(barWidth, barHeight * 0.75f, 0.006f), new Vector3(0f, 0f, -0.006f));
            _barRoot.gameObject.SetActive(false);

            // 組み込みフォント。見つからなくても HP バーと Editor の画面表示は動く
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // プレイヤーの HP（Q3）：視界の左下に固定（F4）。敵を見ていなくても被弾が分かるように、敵のバーとは分ける
            BuildPlayerHud(font);
            _playerRoot.gameObject.SetActive(false);
            AttachPlayerHudToCamera();

            // 攻撃の予告の印（Q3）
            var warning = PlaceholderMaterial.CreateShape(PrimitiveType.Sphere, "AttackWarning");
            warning.transform.SetParent(transform, false);
            warning.transform.localScale = Vector3.one * 0.15f;
            PlaceholderMaterial.Apply(warning.GetComponent<Renderer>(), warningColor);
            _warning = warning.transform;
            warning.SetActive(false);

            var label = new GameObject("VictoryLabel");
            label.transform.SetParent(transform, false);
            _victory = label.AddComponent<TextMesh>();
            _victory.text = "VICTORY";
            _victory.anchor = TextAnchor.MiddleCenter;
            _victory.alignment = TextAlignment.Center;
            _victory.fontSize = 96;
            _victory.characterSize = 0.012f;
            _victory.color = victoryColor;
            if (font != null)
            {
                _victory.font = font;
                label.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }

            label.SetActive(false);
        }

        private void OnDestroy()
        {
            // カメラの子に移しているので、自分と一緒には消えない。シーンの作り直しで残らないよう明示的に消す
            if (_playerRoot != null) Destroy(_playerRoot.gameObject);
            foreach (var m in _hudMaterials) Destroy(m);
            _hudMaterials.Clear();
        }

        private void OnEnable()
        {
            Font.textureRebuilt += OnFontTextureRebuilt;
        }

        private void OnDisable()
        {
            Font.textureRebuilt -= OnFontTextureRebuilt;
        }

        // 動的フォントは文字が増えると画像を作り直すことがある。HUD の文字のマテリアルにも新しい画像を渡す
        private void OnFontTextureRebuilt(Font font)
        {
            RefreshLabelTexture(_playerNameLabel, font);
            RefreshLabelTexture(_playerHpLabel, font);
        }

        private static void RefreshLabelTexture(TextMesh label, Font font)
        {
            if (label == null || label.font != font) return;
            var material = label.GetComponent<MeshRenderer>().sharedMaterial;
            if (material != null && material.shader == s_HudShader) material.mainTexture = font.material.mainTexture;
        }

        /// <summary>HP バーを付ける敵と、その体の高さ。</summary>
        public void Bind(Transform enemy, float bodyHeight)
        {
            _target = enemy;
            _targetHeight = bodyHeight;
            _barRoot.gameObject.SetActive(enemy != null);
            if (_playerRoot != null) _playerRoot.gameObject.SetActive(enemy != null);
            if (enemy != null) _diagnoseAt = Time.time + 2f;
        }

        public void SetHealth(int current, int max)
        {
            _ratio = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;
            if (_fill == null) return;
            // 左端を固定して右から減らす
            _fill.localScale = new Vector3(barWidth * _ratio, barHeight * 0.75f, 0.006f);
            _fill.localPosition = new Vector3(-(1f - _ratio) * barWidth * 0.5f, 0f, -0.006f);
            _fill.gameObject.SetActive(_ratio > 0f);
        }

        /// <summary>プレイヤーの HP（Q3）。</summary>
        public void SetPlayerHealth(int current, int max)
        {
            _playerRatio = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;
            if (_playerFill == null) return;
            _playerFill.localScale = new Vector3(playerBarWidth * _playerRatio, playerBarHeight * 0.75f, 0.003f);
            _playerFill.localPosition = new Vector3(-(1f - _playerRatio) * playerBarWidth * 0.5f, 0f, -0.003f);
            _playerFill.gameObject.SetActive(_playerRatio > 0f);
            if (_playerHpLabel != null) _playerHpLabel.text = $"{Mathf.Max(0, current)}/{max}";
        }

        /// <summary>HUD に出すプレイヤー名。</summary>
        public void SetPlayerName(string displayName)
        {
            playerName = displayName ?? string.Empty;
            if (_playerNameLabel != null) _playerNameLabel.text = playerName;
        }

        /// <summary>アイコンの円に貼る画像。null なら無地の円に戻す。</summary>
        public void SetPlayerIcon(Texture icon)
        {
            playerIcon = icon;
            if (_playerIconRenderer == null) return;
            var material = _playerIconRenderer.sharedMaterial;
            material.mainTexture = icon;
            // 画像があるときは色を掛けない（白）。無いときは空き枠の色
            material.color = icon != null ? Color.white : playerIconSlotColor;
        }

        /// <summary>敵の攻撃の予備動作の予告（Q3）。</summary>
        public void ShowAttackWarning(bool visible)
        {
            if (_warning != null && _warning.gameObject.activeSelf != visible) _warning.gameObject.SetActive(visible);
        }

        public void HideHealthBar()
        {
            _barRoot.gameObject.SetActive(false);
            if (_playerRoot != null) _playerRoot.gameObject.SetActive(false);
        }

        /// <summary>撃破の表示。position は敵の足元。</summary>
        public void ShowVictory(bool visible, Vector3 position)
        {
            ShowResult(visible, true, position);
        }

        /// <summary>決着の表示（勝利なら VICTORY、敗北なら DEFEAT）。position は敵の足元。</summary>
        public void ShowResult(bool visible, bool victory, Vector3 position)
        {
            _victory.text = victory ? "VICTORY" : "DEFEAT";
            _victory.color = victory ? victoryColor : defeatColor;
            _victoryAnchor = position + Vector3.up * victoryHeight;
            _victory.gameObject.SetActive(visible);
        }

        private void LateUpdate()
        {
            if (_camera == null) _camera = Camera.main;
            // カメラが後から用意された・差し替わったときに付け直す（カメラが無い間は何もしない）
            if (_camera != null && _playerRoot != null && _playerRoot.parent != _camera.transform) AttachPlayerHudToCamera();
            if (_diagnoseAt > 0f && Time.time >= _diagnoseAt)
            {
                _diagnoseAt = -1f;
                Debug.Log($"[OrdinalScale][Q7] 表示の診断 HPバー: {PlaceholderMaterial.DescribeCamera(_camera)} | " +
                          $"root active={_barRoot.gameObject.activeInHierarchy} pos={_barRoot.position.ToString("F2")} target={(_target != null ? _target.name + " " + _target.position.ToString("F2") : "なし")} | " +
                          $"{PlaceholderMaterial.Describe(_barRoot.GetChild(0).GetComponent<Renderer>(), _camera)} | " +
                          $"{PlaceholderMaterial.Describe(_fill.GetComponent<Renderer>(), _camera)} | " +
                          $"比較 敵 {(_target != null ? PlaceholderMaterial.Describe(_target.GetComponentInChildren<Renderer>(), _camera) : "-")} | " +
                          $"プレイヤーHP(F4) active={_playerRoot.gameObject.activeInHierarchy} parent={(_playerRoot.parent != null ? _playerRoot.parent.name : "なし")} local={_playerRoot.localPosition.ToString("F2")}", this);
            }

            if (_camera == null) return;
            var cam = _camera.transform.position;

            if (_barRoot.gameObject.activeSelf && _target != null)
            {
                if (!_target.gameObject.activeInHierarchy)
                {
                    _barRoot.gameObject.SetActive(false);
                }
                else
                {
                    var p = _target.position + Vector3.up * (_targetHeight + barAboveHead);
                    _barRoot.SetPositionAndRotation(p, Billboard(p, cam));
                }
            }

            if (_warning != null && _warning.gameObject.activeSelf && _target != null)
            {
                _warning.position = _target.position + Vector3.up * (_targetHeight + barAboveHead + barHeight * 2.5f);
            }

            if (_victory.gameObject.activeSelf)
            {
                _victory.transform.SetPositionAndRotation(_victoryAnchor, Billboard(_victoryAnchor, cam));
            }
        }

        // 左下の HUD：アイコンの円の中心を原点に、右へ「名前・HP 数値」の行と HP バーを並べ、暗い下地を敷く。
        // 明るい現実の背景（パススルー）の上でも読めるよう、下地は不透明の暗色にする
        private void BuildPlayerHud(Font font)
        {
            _playerRoot = new GameObject("PlayerHud").transform;
            _playerRoot.SetParent(transform, false);

            var r = playerIconDiameter * 0.5f;
            var left = r + 0.012f;                       // 名前とバーの左端
            var right = left + playerBarWidth;           // HP 数値とバーの右端
            var plateLeft = -r - 0.01f;
            var plateRight = right + 0.012f;
            var plateHeight = playerIconDiameter + 0.016f;
            // 最後の引数は HUD 内の描画順（大きいほど上に重なる）。最前面に描くので奥行きでは決まらない
            CreateQuad("PlayerHudPlate", _playerRoot, playerHudPlateColor,
                new Vector3(plateRight - plateLeft, plateHeight, 0.002f), new Vector3((plateLeft + plateRight) * 0.5f, 0f, 0.004f), 0);

            // アイコンの円：外周の明るい輪と、画像を貼る内側の円
            CreateDisc("PlayerIconRing", _playerRoot, playerIconRingColor, playerIconDiameter + 0.008f, new Vector3(0f, 0f, 0.001f), 1);
            _playerIconRenderer = CreateDisc("PlayerIcon", _playerRoot, playerIconSlotColor, playerIconDiameter, new Vector3(0f, 0f, -0.001f), 2).GetComponent<Renderer>();
            if (playerIcon != null) SetPlayerIcon(playerIcon);

            // 1行目：名前（左）と HP 数値（右）。2行目：HP バー
            _playerNameLabel = CreateHudLabel("PlayerName", _playerRoot, font, new Vector3(left, 0.004f, -0.003f), TextAnchor.LowerLeft, 0.0026f, Color.white, 5);
            _playerNameLabel.text = playerName;
            _playerHpLabel = CreateHudLabel("PlayerHpValue", _playerRoot, font, new Vector3(right, 0.004f, -0.003f), TextAnchor.LowerRight, 0.0022f, new Color(0.75f, 0.85f, 1f), 5);

            var bar = new GameObject("PlayerHealthBar").transform;
            bar.SetParent(_playerRoot, false);
            bar.localPosition = new Vector3(left + playerBarWidth * 0.5f, -0.016f, 0f);
            CreateQuad("PlayerBack", bar, barBackColor, new Vector3(playerBarWidth, playerBarHeight, 0.002f), Vector3.zero, 3);
            _playerFill = CreateQuad("PlayerFill", bar, playerFillColor, new Vector3(playerBarWidth, playerBarHeight * 0.75f, 0.003f), new Vector3(0f, 0f, -0.003f), 4);
            // 実機の切り分け用（診断の行は長くて途中で切れるため別に出す）
            Debug.Log($"[OrdinalScale][F4] プレイヤーHUD shader={(s_HudShader != null ? s_HudShader.name : "仮マテリアル")} offset={playerHudOffset.ToString("F2")} scale={playerHudScale:F2}", this);
        }

        // HUD 専用シェーダーが使えれば最前面・光なしのマテリアルを付ける。使えなければ従来の仮マテリアル（奥行きで隠れることがある）
        private Material ApplyHud(Renderer renderer, Color color, int order)
        {
            if (!s_HudShaderLoaded)
            {
                s_HudShaderLoaded = true;
                s_HudShader = Resources.Load<Shader>("OrdinalScale/HudOverlay");
                if (s_HudShader == null || !s_HudShader.isSupported)
                {
                    Debug.LogWarning("[OrdinalScale] HUD 用シェーダー OrdinalScale/HudOverlay が使えません。プレイヤー HP は仮マテリアルで描くため、敵の体に隠れることがあります。");
                    s_HudShader = null;
                }
            }

            if (s_HudShader == null) return PlaceholderMaterial.Apply(renderer, color);
            var material = new Material(s_HudShader) { color = color, renderQueue = 4000 + order };
            _hudMaterials.Add(material);
            renderer.sharedMaterial = material;
            return material;
        }

        // 円盤：円柱を薄くして、面をカメラ（-Z）へ向ける
        private Transform CreateDisc(string name, Transform parent, Color color, float diameter, Vector3 localPosition, int hudOrder)
        {
            var go = PlaceholderMaterial.CreateShape(PrimitiveType.Cylinder, name);
            go.transform.SetParent(parent, false);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(diameter, 0.001f, diameter);
            go.transform.localPosition = localPosition;
            ApplyHud(go.GetComponent<Renderer>(), color, hudOrder);
            return go.transform;
        }

        private TextMesh CreateHudLabel(string name, Transform parent, Font font, Vector3 localPosition, TextAnchor anchor, float characterSize, Color color, int hudOrder)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var t = go.AddComponent<TextMesh>();
            t.anchor = anchor;
            t.alignment = anchor == TextAnchor.LowerRight ? TextAlignment.Right : TextAlignment.Left;
            t.fontSize = 96;
            t.characterSize = characterSize;
            t.color = color;
            if (font != null)
            {
                t.font = font;
                var renderer = go.GetComponent<MeshRenderer>();
                var material = ApplyHud(renderer, Color.white, hudOrder);
                if (material != null && material.shader == s_HudShader)
                {
                    // 文字の形だけをフォントの画像から取り、色は TextMesh.color（頂点色）
                    material.mainTexture = font.material.mainTexture;
                    material.SetFloat("_TextMode", 1f);
                }
                else
                {
                    renderer.sharedMaterial = font.material;
                }
            }

            return t;
        }

        // カメラの子にする：LateUpdate で毎回置き直すと、XR の頭の姿勢の更新（描画直前）より1フレーム遅れて揺れて見えるため
        private void AttachPlayerHudToCamera()
        {
            if (_camera == null) _camera = Camera.main;
            if (_camera == null || _playerRoot == null) return;
            _playerRoot.SetParent(_camera.transform, false);
            _playerRoot.localPosition = playerHudOffset;
            _playerRoot.localRotation = Quaternion.identity;
            _playerRoot.localScale = Vector3.one * playerHudScale;
        }

        // 表示物の +Z をカメラと反対に向ける（文字が正しく読める向き）。水平だけ回し、傾けない
        private static Quaternion Billboard(Vector3 position, Vector3 camera)
        {
            var away = position - camera;
            away.y = 0f;
            return away.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(away.normalized, Vector3.up) : Quaternion.identity;
        }

        // hudOrder が 0 以上なら HUD 専用マテリアル（最前面）、負なら仮マテリアル
        private Transform CreateQuad(string name, Transform parent, Color color, Vector3 scale, Vector3 localPosition, int hudOrder = -1)
        {
            // 表示専用。剣の判定は物理を使わないので、当たり判定は持たせない
            var go = PlaceholderMaterial.CreateShape(PrimitiveType.Cube, name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = scale;
            go.transform.localPosition = localPosition;
            if (hudOrder >= 0) ApplyHud(go.GetComponent<Renderer>(), color, hudOrder);
            else PlaceholderMaterial.Apply(go.GetComponent<Renderer>(), color);
            return go.transform;
        }
    }
}
