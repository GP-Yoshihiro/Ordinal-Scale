using System.Collections.Generic;
using System.Text;
using OrdinalScale.Core.Combat;
using OrdinalScale.Gameplay.Rendering;
using UnityEngine;

namespace OrdinalScale.Gameplay.Combat
{
    /// <summary>
    /// Q-7：ヘッドセット内で読める攻撃の反応。SwordHitDetector が持ち、判定の結果（StrikeEvent）を表示するだけで判定は変えない。
    ///
    /// - 命中した場所：敵の体（当たり判定のカプセル）の表面に小さな球。命中は赤、ゆっくり接触は青、同じ振りでの再接触は紫。
    /// - 剣筋：命中した一振りで刃が体の近くを通った道筋を、プレイヤーから見える側の体の表面に線で描く（振り終わり後もしばらく残す）。
    /// - 接触ログ：敵の右横（プレイヤーから見て）に、命中・ゆっくり接触・同じ振りで再接触・空振りを色分けして数行出す。各行は数秒で消える。
    ///
    /// どれもワールド空間で敵と同じ奥行きに置く（頭に固定しない）ので、左右の目で同じ位置に一重に見える。
    /// 線と球は敵の足元に合わせて動く（敵が動いても体の上に残る）。描く面は当たり判定のカプセルで、Fab モデルの見た目とは少しずれることがある。
    /// </summary>
    internal sealed class StrikeFeedbackView
    {
        private const int MarkerCount = 4;
        private const int MaxPathPoints = 64;
        private const int MaxLogLines = 4;

        // 刃が体の表面からこの距離までに来た位置を剣筋に入れる（m）
        private const float PathMargin = 0.12f;
        // 線・球を体の表面から浮かせる量（m）。体に埋もれないように
        private const float SurfaceLift = 0.012f;

        private readonly Color _hitColor;
        private readonly Color _slowColor;
        private readonly Color _repeatColor;
        private readonly Color _slashColor = new Color(1f, 0.6f, 0.1f);
        private readonly Color _whiffColor = new Color(0.85f, 0.85f, 0.85f);
        private readonly Color _heldColor = new Color(0.55f, 0.7f, 0.85f);

        private readonly float _markerSeconds = 1.5f;
        private readonly float _slashSeconds = 1.5f;
        private readonly float _logSeconds = 3f;
        private readonly float _fadeSeconds = 0.5f;
        private readonly float _markerSize = 0.05f;
        private readonly float _slashWidth = 0.018f;

        private readonly Transform _root;
        private readonly Transform[] _markers = new Transform[MarkerCount];
        private readonly Material[] _markerMaterials = new Material[MarkerCount];
        private readonly float[] _markerUntil = new float[MarkerCount];
        private int _nextMarker;

        private readonly LineRenderer _slash;
        private readonly List<Vector3> _path = new List<Vector3>(MaxPathPoints);
        private int _slashSwingId = -1;
        private bool _slashGrowing;
        private float _slashUntil;

        private readonly TextMesh _log;
        private readonly List<LogLine> _lines = new List<LogLine>(MaxLogLines + 1);
        private readonly StringBuilder _text = new StringBuilder(256);

        private bool _diagnosed;
        private bool _reportedNoCamera;
        private float _diagnoseAt = -1f;
        private int _diagnoseMarker;

        private readonly struct LogLine
        {
            public readonly string Text;
            public readonly Color Color;
            public readonly float Until;

            public LogLine(string text, Color color, float until)
            {
                Text = text;
                Color = color;
                Until = until;
            }
        }

        public StrikeFeedbackView(Transform parent, Color hitColor, Color slowColor, Color repeatColor)
        {
            _hitColor = hitColor;
            _slowColor = slowColor;
            _repeatColor = repeatColor;

            // 敵の足元に毎フレーム合わせる入れ物（敵の子にはしない：敵の点滅の対象に入らないように）
            _root = new GameObject("StrikeFeedback").transform;
            _root.SetParent(parent, false);

            for (var i = 0; i < MarkerCount; i++)
            {
                var marker = PlaceholderMaterial.CreateShape(PrimitiveType.Sphere, "ContactMarker");
                marker.transform.SetParent(_root, false);
                marker.transform.localScale = Vector3.one * _markerSize;
                _markerMaterials[i] = PlaceholderMaterial.Apply(marker.GetComponent<Renderer>(), hitColor);
                marker.SetActive(false);
                _markers[i] = marker.transform;
            }

            var slash = new GameObject("SlashLine");
            slash.transform.SetParent(_root, false);
            _slash = slash.AddComponent<LineRenderer>();
            _slash.useWorldSpace = false;
            _slash.positionCount = 0;
            _slash.widthMultiplier = _slashWidth;
            _slash.numCapVertices = 2;
            _slash.numCornerVertices = 2;
            _slash.generateLightingData = true; // Lit のマテリアルで暗くならないよう法線を作る
            _slash.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _slash.receiveShadows = false;
            PlaceholderMaterial.Apply(_slash, _slashColor);
            slash.SetActive(false);

            // 接触ログは敵の横に置く（root とは別：向きはカメラに合わせる）
            var label = new GameObject("ContactLog");
            label.transform.SetParent(parent, false);
            _log = label.AddComponent<TextMesh>();
            _log.anchor = TextAnchor.UpperLeft;
            _log.alignment = TextAlignment.Left;
            _log.fontSize = 64;
            _log.characterSize = 0.0065f;
            _log.richText = true;
            _log.color = Color.white;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font != null)
            {
                _log.font = font;
                label.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }

            label.SetActive(false);
        }

        /// <summary>敵の足元に入れ物を合わせ、時間切れの表示を消す。毎フレーム、出来事の処理より先に呼ぶ。</summary>
        public void Tick(Transform enemy, bool hasBody, in BodyCapsule body, Camera camera, float now)
        {
            if (enemy != null) _root.SetPositionAndRotation(enemy.position, enemy.rotation);

            // 実機で球・線が見えないときの切り分け（Q-7）：最初の接触の0.2秒後に1回だけ状態をログに出す
            if (_diagnoseAt > 0f && now >= _diagnoseAt)
            {
                _diagnoseAt = -1f;
                Debug.Log($"[OrdinalScale][Q7] 表示の診断 接触: {PlaceholderMaterial.DescribeCamera(camera)} | " +
                          $"root parent={(_root.parent != null ? _root.parent.name : "なし")} pos={_root.position.ToString("F2")} lossyScale={_root.lossyScale.ToString("F3")} | " +
                          $"{PlaceholderMaterial.Describe(_markers[_diagnoseMarker].GetComponent<Renderer>(), camera)} | " +
                          $"slash points={_slash.positionCount} width={_slash.widthMultiplier:0.000} {PlaceholderMaterial.Describe(_slash, camera)} | " +
                          $"{PlaceholderMaterial.Describe(_log.GetComponent<Renderer>(), camera)}");
            }

            for (var i = 0; i < MarkerCount; i++)
            {
                if (!_markers[i].gameObject.activeSelf) continue;
                var left = _markerUntil[i] - now;
                if (left <= 0f) _markers[i].gameObject.SetActive(false);
                else _markers[i].localScale = Vector3.one * (_markerSize * Mathf.Clamp01(left / _fadeSeconds + 0.3f));
            }

            if (_slash.gameObject.activeSelf && !_slashGrowing)
            {
                var left = _slashUntil - now;
                if (left <= 0f) _slash.gameObject.SetActive(false);
                else _slash.widthMultiplier = _slashWidth * Mathf.Clamp01(left / _fadeSeconds);
            }

            UpdateLog(hasBody, body, camera, now);
        }

        /// <summary>振りの始まり：剣筋の記録をこの振りの分だけにする。</summary>
        public void OnSwingStarted()
        {
            if (_slashGrowing) FreezeSlash(Time.time);
            _path.Clear();
        }

        /// <summary>振りの最中の刃。体の近くを通ったら剣筋の点として残す（命中した振りなら線を伸ばす）。</summary>
        public void AddPathSample(in BladeSample blade, in BodyCapsule body, Camera camera)
        {
            if (!blade.IsTracked || camera == null) return;
            var c = SwordContact.ClosestToAxis(blade, body);
            if (c.Distance > body.Radius + PathMargin) return;
            AddPathPoint(OnFrontSurface(new Vector3(c.BladeX, c.BladeY, c.BladeZ), body, camera.transform.position));
            if (_slashGrowing) RedrawSlash();
        }

        /// <summary>命中・ゆっくり接触・同じ振りで再接触。contact は刃が体に届いた位置。</summary>
        public void OnContact(in StrikeEvent e, in BladeAxisPoints contact, in BodyCapsule body, Camera camera, float now)
        {
            if (camera == null)
            {
                if (!_reportedNoCamera) Debug.LogWarning("[OrdinalScale][Q7] 表示の診断 接触: カメラが見つからないため球と剣筋を出せません（Camera.main が null）");
                _reportedNoCamera = true;
                return;
            }

            var point = OnFrontSurface(new Vector3(contact.BladeX, contact.BladeY, contact.BladeZ), body, camera.transform.position);
            var color = e.Kind == StrikeEventKind.Hit ? _hitColor : e.Kind == StrikeEventKind.SlowContact ? _slowColor : _repeatColor;
            ShowMarker(point, color, now);

            if (e.Kind != StrikeEventKind.Hit) return;
            AddPathPoint(point);
            _slashSwingId = e.SwingId;
            _slashGrowing = true;
            _slash.widthMultiplier = _slashWidth;
            _slash.gameObject.SetActive(true);
            RedrawSlash();
        }

        /// <summary>振りの終わり：命中した振りなら剣筋を止めて、しばらく残す。</summary>
        public void OnSwingEnded(int swingId, float now)
        {
            if (_slashGrowing && swingId == _slashSwingId) FreezeSlash(now);
            _path.Clear();
        }

        /// <summary>接触ログに1行足す（ログに出さない出来事は無視する）。</summary>
        public void Log(in StrikeEvent e, float now)
        {
            string text;
            Color color;
            switch (e.Kind)
            {
                case StrikeEventKind.Hit:
                    text = $"命中  {e.Speed:0.0} m/s";
                    color = _hitColor;
                    break;
                case StrikeEventKind.SlowContact:
                    text = $"ゆっくり接触（不命中） {e.Speed:0.0} m/s";
                    color = _slowColor;
                    break;
                case StrikeEventKind.RepeatContact:
                    text = "同じ振りで再接触（不命中）";
                    color = _repeatColor;
                    break;
                case StrikeEventKind.SwingEnded when e.Outcome == SwingOutcome.Whiff:
                    text = $"空振り  最高 {e.Speed:0.0} m/s";
                    color = _whiffColor;
                    break;
                case StrikeEventKind.SwingEnded when e.Outcome == SwingOutcome.ContactWithoutHit:
                    text = "触れ続け（不命中）";
                    color = _heldColor;
                    break;
                default:
                    return;
            }

            _lines.Insert(0, new LogLine(text, color, now + _logSeconds));
            if (_lines.Count > MaxLogLines) _lines.RemoveAt(_lines.Count - 1);
        }

        /// <summary>敵が置き直された・消えたとき：体の上の線と球を消す（ログは残す）。</summary>
        public void ClearOnBody()
        {
            for (var i = 0; i < MarkerCount; i++) _markers[i].gameObject.SetActive(false);
            _slash.gameObject.SetActive(false);
            _slashGrowing = false;
            _path.Clear();
        }

        /// <summary>判定を止めたとき（撃破後など）：すべて消す。</summary>
        public void HideAll()
        {
            ClearOnBody();
            _lines.Clear();
            _log.gameObject.SetActive(false);
        }

        private void ShowMarker(Vector3 worldPoint, Color color, float now)
        {
            var i = _nextMarker;
            _nextMarker = (_nextMarker + 1) % MarkerCount;
            _markers[i].localPosition = _root.InverseTransformPoint(worldPoint);
            _markers[i].localScale = Vector3.one * _markerSize;
            _markerMaterials[i].color = color;
            _markerUntil[i] = now + _markerSeconds;
            _markers[i].gameObject.SetActive(true);
            if (!_diagnosed)
            {
                _diagnosed = true;
                _diagnoseAt = now + 0.2f;
                _diagnoseMarker = i;
            }
        }

        private void AddPathPoint(Vector3 worldPoint)
        {
            if (_path.Count >= MaxPathPoints) return;
            var local = _root.InverseTransformPoint(worldPoint);
            if (_path.Count > 0 && (_path[_path.Count - 1] - local).sqrMagnitude < 1e-6f) return;
            _path.Add(local);
        }

        private void RedrawSlash()
        {
            _slash.positionCount = _path.Count;
            for (var i = 0; i < _path.Count; i++) _slash.SetPosition(i, _path[i]);
        }

        private void FreezeSlash(float now)
        {
            _slashGrowing = false;
            _slashUntil = now + _slashSeconds;
        }

        private void UpdateLog(bool hasBody, in BodyCapsule body, Camera camera, float now)
        {
            for (var i = _lines.Count - 1; i >= 0; i--)
            {
                if (_lines[i].Until <= now) _lines.RemoveAt(i);
            }

            var visible = _lines.Count > 0 && hasBody && camera != null;
            if (_log.gameObject.activeSelf != visible) _log.gameObject.SetActive(visible);
            if (!visible) return;

            // 消える前の0.5秒は薄くするので、行があるあいだは毎フレーム作り直す
            _text.Clear();
            for (var i = 0; i < _lines.Count; i++)
            {
                var c = _lines[i].Color;
                c.a = Mathf.Clamp01((_lines[i].Until - now) / _fadeSeconds);
                if (i > 0) _text.Append('\n');
                _text.Append("<color=#").Append(ColorUtility.ToHtmlStringRGBA(c)).Append('>').Append(_lines[i].Text).Append("</color>");
            }

            _log.text = _text.ToString();

            // プレイヤーから見て敵の右横、胸の高さ。敵と同じ奥行きなので左右の目でずれない
            var cam = camera.transform.position;
            var axis = new Vector3(body.BaseX, body.BaseY, body.BaseZ);
            var toCam = cam - axis;
            toCam.y = 0f;
            toCam = toCam.sqrMagnitude > 1e-6f ? toCam.normalized : Vector3.back;
            var viewerRight = Vector3.Cross(toCam, Vector3.up);
            var p = axis + Vector3.up * (body.Height * 0.72f) + viewerRight * (body.Radius + 0.25f);
            var away = p - cam;
            away.y = 0f;
            var rotation = away.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(away.normalized, Vector3.up) : Quaternion.identity;
            _log.transform.SetPositionAndRotation(p, rotation);
        }

        /// <summary>
        /// 点 p を、プレイヤー（cam）から見える側のカプセル表面へ移す。高さはそのまま（体の範囲に収める）、
        /// 横の位置は体の幅に収める。体を貫く刃でも、線が体の裏側へ飛ばないようにするため。
        /// </summary>
        private static Vector3 OnFrontSurface(Vector3 p, in BodyCapsule body, Vector3 cam)
        {
            var axis = new Vector3(body.BaseX, 0f, body.BaseZ);
            var toCam = cam - axis;
            toCam.y = 0f;
            toCam = toCam.sqrMagnitude > 1e-6f ? toCam.normalized : Vector3.back;
            var side = Vector3.Cross(Vector3.up, toCam);

            var y = Mathf.Clamp(p.y, body.BaseY + 0.02f, body.BaseY + body.Height - 0.02f);
            var r = body.Radius;
            if (y < body.AxisBottomY) r = Mathf.Sqrt(Mathf.Max(0f, r * r - (body.AxisBottomY - y) * (body.AxisBottomY - y)));
            else if (y > body.AxisTopY) r = Mathf.Sqrt(Mathf.Max(0f, r * r - (y - body.AxisTopY) * (y - body.AxisTopY)));

            var offset = p - axis;
            offset.y = 0f;
            var lateral = Mathf.Clamp(Vector3.Dot(offset, side), -r * 0.95f, r * 0.95f);
            var depth = Mathf.Sqrt(Mathf.Max(0f, r * r - lateral * lateral));
            return new Vector3(body.BaseX, y, body.BaseZ) + side * lateral + toCam * (depth + SurfaceLift);
        }
    }
}
