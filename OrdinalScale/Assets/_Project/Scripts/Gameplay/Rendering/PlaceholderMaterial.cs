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

            // 組み込みリソースのメッシュ（Cube.fbx など）。読めなければ CreatePrimitive から1回だけ借りる
            var mesh = Resources.GetBuiltinResource<Mesh>(type + ".fbx");
            if (mesh == null)
            {
                var temp = GameObject.CreatePrimitive(type);
                mesh = temp.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(temp);
            }

            s_Meshes[index] = mesh;
            return mesh;
        }
    }
}
