using UnityEngine;

namespace OrdinalScale.Gameplay.Rendering
{
    /// <summary>
    /// 実行時に CreatePrimitive で作る仮の表示物（敵・刃・HP バー・予告・選択パネル）の共通マテリアル。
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
    }
}
