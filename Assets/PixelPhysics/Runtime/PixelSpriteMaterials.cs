using UnityEngine;

namespace PixelPhysics
{
    /// <summary>
    /// Materiały dla grafiki 2D, która ma trafiać na ekran w swoim własnym kolorze.
    /// Domyślny <c>Sprite-Lit-Default</c> przepuszcza sprite'a przez światła 2D — bez lampy
    /// obejmującej dany obszar wychodzi z tego czarny prostokąt zamiast zadanego koloru.
    /// </summary>
    public static class PixelSpriteMaterials
    {
        private const string UrpUnlit = "Universal Render Pipeline/2D/Sprite-Unlit-Default";
        private const string BuiltinSprite = "Sprites/Default";

        /// <summary>
        /// Nowy materiał bez oświetlenia. Zwraca null, gdy w projekcie nie ma żadnego z shaderów —
        /// wołający zostaje wtedy przy materiale domyślnym zamiast dostać wyjątek.
        /// Materiał należy do wołającego: trzeba go zniszczyć razem z obiektem.
        /// </summary>
        public static Material CreateUnlit(string name = "PixelUnlit")
        {
            Shader shader = Shader.Find(UrpUnlit) ?? Shader.Find(BuiltinSprite);
            if (shader == null) return null;

            return new Material(shader)
            {
                name = name,
                hideFlags = HideFlags.DontSave,
            };
        }
    }
}
