using UnityEngine;

namespace OrdinalScale.Gameplay.Rendering
{
    /// <summary>
    /// 実行時に CreateShape で作る仮の表示物（敵・刃・HP バー・予告・選択パネル）の共通マテリアル。
    /// CreatePrimitive が付ける既定マテリアルは Editor では URP/Lit だが、プレイヤーでは URP のシェーダーを
    /// どのアセットも参照していないとビルドから外れ、マゼンタ（エラー表示）になる（Q5 段階 A で確認）。
    /// そこで Resources に置いた URP/Lit のマテリアル（Editor ツールが作る）を元にし、ビルドに必ず入るようにする。
    /// </summary>
    public static class PlaceholderMaterial
    {
        /// <summary>Resources からの読み込みパス（実体は Assets/_Project/Resources/OrdinalScale/PlaceholderLit.mat）。</summary>
        public const string ResourcePath = "OrdinalScale/PlaceholderLit";

        private static Material s_Base;
        private static bool s_Loaded;

        /// <summary>元のマテリアル。見つからなければ null（警告を1回だけ出す）。</summary>
        public static Material Base
        {
            get
            {
                if (!s_Loaded)
                {
                    s_Loaded = true;
                    s_Base = Resources.Load<Material>(ResourcePath);
                    if (s_Base == null)
                        Debug.LogWarning($"[OrdinalScale] Resources/{ResourcePath} がありません。仮の表示物が描画パイプライン既定のマテリアルになり、ビルドではマゼンタになることがあります。");
                }

                return s_Base;
            }
        }

        /// <summary>
        /// 共通マテリアルを付けたうえで、この Renderer 専用の複製を作って色を変え、その複製を返す。
        /// 返した複製は呼び出し側で色を変え続けてよい（他の表示物には影響しない）。
        /// </summary>
        public static Material Apply(Renderer renderer, Color color)
        {
            if (renderer == null) return null;
            var baseMaterial = Base;
            if (baseMaterial != null) renderer.sharedMaterial = baseMaterial;
            var material = renderer.material;
            material.color = color;
            return material;
        }

        /// <summary>
        /// 実機で「表示物が見えない」ときの切り分け用（Q-7）。表示物の状態を1行にまとめる：
        /// 有効か・位置・カメラからの距離・実寸・前フレームで描画されたか（isVisible）・メッシュ・シェーダー・色。
        /// </summary>
        public static string Describe(Renderer renderer, Camera camera)
        {
            if (renderer == null) return "renderer=なし";
            var t = renderer.transform;
            var mesh = renderer.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
            var material = renderer.sharedMaterial;
            var dist = camera != null ? Vector3.Distance(camera.transform.position, t.position).ToString("0.00") + "m" : "-";
            return $"{t.name} active={t.gameObject.activeInHierarchy} enabled={renderer.enabled} visible={renderer.isVisible} " +
                   $"pos={t.position.ToString("F2")} camDist={dist} lossyScale={t.lossyScale.ToString("F3")} " +
                   $"bounds={renderer.bounds.size.ToString("F3")} layer={t.gameObject.layer} " +
                   $"mesh={(mesh != null ? mesh.name + "/" + mesh.vertexCount : "なし")} " +
                   $"shader={(material != null && material.shader != null ? material.shader.name + (material.shader.isSupported ? "" : "(非対応)") : "なし")} " +
                   $"color={(material != null && material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor").ToString("F2") : "-")}";
        }

        /// <summary>カメラの状態（Q-7 の切り分け用）。</summary>
        public static string DescribeCamera(Camera camera)
        {
            if (camera == null) return "camera=なし（Camera.main が null）";
            return $"camera={camera.name} pos={camera.transform.position.ToString("F2")} cullingMask=0x{camera.cullingMask:X} " +
                   $"near={camera.nearClipPlane:0.###} far={camera.farClipPlane:0.#} stereo={camera.stereoEnabled}";
        }

        private static readonly Mesh[] s_Meshes = new Mesh[6];

        /// <summary>
        /// GameObject.CreatePrimitive と同じ形の表示物を、コライダーを付けずに作る（MeshFilter と MeshRenderer だけ）。
        /// CreatePrimitive は物理モジュールがビルドから外れた実機で SphereCollider／CapsuleCollider を付けられず、
        /// 毎回エラーを出していた（Q5 実機ログ、F5）。剣の命中も選択も物理を使わないので、当たり判定は要らない。
        /// マテリアルは呼び出し側で Apply する。
        /// </summary>
        public static GameObject CreateShape(PrimitiveType type, string name)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = PrimitiveMesh(type);
            go.AddComponent<MeshRenderer>();
            return go;
        }

        private static Mesh PrimitiveMesh(PrimitiveType type)
        {
            var index = (int)type;
            if (s_Meshes[index] != null) return s_Meshes[index];

            // 組み込みリソースのメッシュ。CreatePrimitive が使う基本形は "New-Sphere.fbx" などで、
            // "Sphere.fbx"／"Capsule.fbx" は大きさの違う別のメッシュ（実機で球が約2.2倍、敵の体が高さ 3.2 m になり、
            // HP バーや接触の球・剣筋がその中に埋もれた。Q-7 実機確認）。そこで寸法が基本形と合うものだけを使う。
            Mesh mesh = null;
            foreach (var candidate in BuiltinMeshNames(type))
            {
                var m = Resources.GetBuiltinResource<Mesh>(candidate);
                if (m != null && HasPrimitiveSize(type, m)) { mesh = m; break; }
            }

            // 見つからなければ CreatePrimitive から1回だけ借りる（実機ではコライダーのエラーが1回出る）
            if (mesh == null)
            {
                Debug.LogWarning($"[OrdinalScale] {type} の組み込みメッシュが基本形の寸法と合わないため、CreatePrimitive から借ります。");
                var temp = GameObject.CreatePrimitive(type);
                mesh = temp.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(temp);
            }

            s_Meshes[index] = mesh;
            return mesh;
        }

        /// <summary>CreateShape が使うメッシュ（Editor の検証から寸法を確かめる）。</summary>
        public static Mesh PrimitiveMeshFor(PrimitiveType type) => PrimitiveMesh(type);

        /// <summary>基本形（CreatePrimitive）のメッシュの寸法（m）。</summary>
        public static Vector3 PrimitiveSize(PrimitiveType type)
        {
            switch (type)
            {
                case PrimitiveType.Capsule:
                case PrimitiveType.Cylinder:
                    return new Vector3(1f, 2f, 1f);
                case PrimitiveType.Plane:
                    return new Vector3(10f, 0f, 10f);
                case PrimitiveType.Quad:
                    return new Vector3(1f, 1f, 0f);
                default:
                    return Vector3.one;
            }
        }

        private static bool HasPrimitiveSize(PrimitiveType type, Mesh mesh)
        {
            return (mesh.bounds.size - PrimitiveSize(type)).sqrMagnitude < 0.01f * 0.01f * 3f;
        }

        private static string[] BuiltinMeshNames(PrimitiveType type)
        {
            switch (type)
            {
                case PrimitiveType.Cube:
                    return new[] { "Cube.fbx" };
                case PrimitiveType.Quad:
                    return new[] { "Quad.fbx" };
                default:
                    return new[] { "New-" + type + ".fbx", type + ".fbx" };
            }
        }
    }
}
