using OrdinalScale.Gameplay.Rendering;
using UnityEngine;

namespace OrdinalScale.Gameplay.Battle
{
    /// <summary>
    /// 戦闘の最小限の表示（E3：HP の減少が見える）。プレハブやマテリアルのアセットを増やさず、実行時にプリミティブで作る。
    /// - 敵の頭上の HP バー（背景＋緑の残量。現在 HP／最大 HP の割合で左詰めに減る（Q-7））。常にカメラの方を向く。
    /// - その下にプレイヤーの HP バー（青。Q3）。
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

        private Transform _barRoot;
        private Transform _fill;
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
            // プレイヤーの HP（Q3）：敵のバーのすぐ下に青で出す（ヘッドセット内でも被弾が分かるように）
            var playerY = -barHeight * 1.4f;
            CreateQuad("PlayerBack", _barRoot, barBackColor, new Vector3(barWidth, barHeight * 0.6f, 0.005f), new Vector3(0f, playerY, 0f));
            _playerFill = CreateQuad("PlayerFill", _barRoot, playerFillColor, new Vector3(barWidth, barHeight * 0.45f, 0.006f), new Vector3(0f, playerY, -0.006f));
            _barRoot.gameObject.SetActive(false);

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

        /// <summary>HP バーを付ける敵と、その体の高さ。</summary>
        public void Bind(Transform enemy, float bodyHeight)
        {
            _target = enemy;
            _targetHeight = bodyHeight;
            _barRoot.gameObject.SetActive(enemy != null);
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
            var y = -barHeight * 1.4f;
            _playerFill.localScale = new Vector3(barWidth * _playerRatio, barHeight * 0.45f, 0.006f);
            _playerFill.localPosition = new Vector3(-(1f - _playerRatio) * barWidth * 0.5f, y, -0.006f);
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
            if (_diagnoseAt > 0f && Time.time >= _diagnoseAt)
            {
                _diagnoseAt = -1f;
                Debug.Log($"[OrdinalScale][Q7] 表示の診断 HPバー: {PlaceholderMaterial.DescribeCamera(_camera)} | " +
                          $"root active={_barRoot.gameObject.activeInHierarchy} pos={_barRoot.position.ToString("F2")} target={(_target != null ? _target.name + " " + _target.position.ToString("F2") : "なし")} | " +
                          $"{PlaceholderMaterial.Describe(_barRoot.GetChild(0).GetComponent<Renderer>(), _camera)} | " +
                          $"{PlaceholderMaterial.Describe(_fill.GetComponent<Renderer>(), _camera)} | " +
                          $"比較 敵 {(_target != null ? PlaceholderMaterial.Describe(_target.GetComponentInChildren<Renderer>(), _camera) : "-")}", this);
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
