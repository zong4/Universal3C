using UnityEngine;

namespace Universal3C.World
{
    /// <summary>
    /// 把灰盒标注写进同一物体上的 TextMesh（内置文字组件，不依赖 TextMeshPro）。
    /// 文字用 Greybox Text 材质画：会被前面的物体挡住。材质不存字体贴图，启用时和字体贴图重建时用 MaterialPropertyBlock 绑上
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TextMesh), typeof(MeshRenderer))]
    public sealed class GreyboxTextLabel : GreyboxLabel
    {
        [Tooltip("字号 1 对应的文字高度（米）")]
        [SerializeField, Min(0.001f)] private float metersPerFontSize = 0.1f;

        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private MaterialPropertyBlock _block;

        public override void SetText(string text, float fontSize)
        {
            var mesh = GetComponent<TextMesh>();
            // TextMesh 的字高约为 characterSize * fontSize / 10 米
            float characterSize = fontSize * metersPerFontSize * 10f / Mathf.Max(1, mesh.fontSize);
            if (mesh.text == text && Mathf.Approximately(mesh.characterSize, characterSize))
                return;

            mesh.text = text;
            mesh.characterSize = characterSize;
            MarkChanged(mesh);
        }

        private void OnEnable()
        {
            Font.textureRebuilt += OnFontTextureRebuilt;
            BindFontTexture();
        }

        private void OnDisable()
        {
            Font.textureRebuilt -= OnFontTextureRebuilt;
        }

        private void OnFontTextureRebuilt(Font font)
        {
            if (this != null && font == GetComponent<TextMesh>().font)
                BindFontTexture();
        }

        private void BindFontTexture()
        {
            var mesh = GetComponent<TextMesh>();
            var meshRenderer = GetComponent<MeshRenderer>();
            if (mesh.font == null || mesh.font.material == null || meshRenderer == null)
                return;
            _block ??= new MaterialPropertyBlock();
            meshRenderer.GetPropertyBlock(_block);
            _block.SetTexture(MainTexId, mesh.font.material.mainTexture);
            meshRenderer.SetPropertyBlock(_block);
        }
    }
}
