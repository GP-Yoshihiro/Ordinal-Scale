using OrdinalScale.Gameplay.Rendering;
using UnityEngine;

namespace OrdinalScale.Gameplay.Battle
{
    /// <summary>
    /// 戦闘の最小限の表示（E3：HP の減少が見える）。プレハブやマテリアルのアセットを増やさず、実行時にプリミティブで作る。
    /// - 敵の頭上の HP バー（背景＋緑の残量。現在 HP／最大 HP の割合で左詰めに減る（Q-7））。常にカメラの方を向く。
    /// - プレイヤーの HP バー（青。Q3）は視界の左上に固定する（F4）。カメラの子にして頭の動きに遅れずに付いてくる。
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

        [Header("プレイヤー HP（視界の左上に固定。F4）")]
        [Tooltip("カメラから見た位置（m）。x が負で左、y が正で上、z が奥行き。視線の約15°左・約10°上（Quest 3 の視野の端より内側で、首を動かさず目だけで読める範囲）。")]
        [SerializeField] private Vector3 playerHudOffset = new Vector3(-0.27f, 0.18f, 1f);
        [SerializeField, Min(0.05f)] private float playerBarWidth = 0.24f;
        [SerializeField, Min(0.005f)] private float playerBarHeight = 0.024f;

        private Transform _barRoot;
        private Transform _fill;
        private Transform _playerRoot;
        private Transform _playerFill;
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

            // プレイヤーの HP（Q3）：視界の左上に固定（F4）。敵を見ていなくても被弾が分かるように、敵のバーとは分ける
            _playerRoot = new GameObject("PlayerHealthBar").transform;
            _playerRoot.SetParent(transform, false);
            CreateQuad("PlayerBack", _playerRoot, barBackColor, new Vector3(playerBarWidth, playerBarHeight, 0.002f), Vector3.zero);
            _playerFill = CreateQuad("PlayerFill", _playerRoot, playerFillColor, new Vector3(playerBarWidth, playerBarHeight * 0.75f, 0.003f), new Vector3(0f, 0f, -0.003f));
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
            // Unity 6 の組み込みフォント。見つからなくても HP バーと Editor の画面表示は動く
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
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

        // カメラの子にする：LateUpdate で毎回置き直すと、XR の頭の姿勢の更新（描画直前）より1フレーム遅れて揺れて見えるため
        private void AttachPlayerHudToCamera()
        {
            if (_camera == null) _camera = Camera.main;
            if (_camera == null || _playerRoot == null) return;
            _playerRoot.SetParent(_camera.transform, false);
            _playerRoot.localPosition = playerHudOffset;
            _playerRoot.localRotation = Quaternion.identity;
        }

        // 表示物の +Z をカメラと反対に向ける（文字が正しく読める向き）。水平だけ回し、傾けない
        private static Quaternion Billboard(Vector3 position, Vector3 camera)
        {
            var away = position - camera;
            away.y = 0f;
            return away.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(away.normalized, Vector3.up) : Quaternion.identity;
        }

        private static Transform CreateQuad(string name, Transform parent, Color color, Vector3 scale, Vector3 localPosition)
        {
            // 表示専用。剣の判定は物理を使わないので、当たり判定は持たせない
            var go = PlaceholderMaterial.CreateShape(PrimitiveType.Cube, name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = scale;
            go.transform.localPosition = localPosition;
            PlaceholderMaterial.Apply(go.GetComponent<Renderer>(), color);
            return go.transform;
        }
    }
}
