using UnityEditor;
using UnityEngine;

namespace PixelPhysics.EditorTools
{
    /// <summary>Skróty w menu Edytora do postawienia gotowego świata pikseli.</summary>
    internal static class PixelPhysicsMenu
    {
        [MenuItem("GameObject/2D Object/Pixel Physics World", false, 12)]
        private static void CreatePixelWorld(MenuCommand command)
        {
            var go = new GameObject("Pixel World");

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingOrder = 0;

            go.AddComponent<PixelWorldBehaviour>();
            go.AddComponent<PixelBrush>();

            GameObjectUtility.SetParentAndAlign(go, command.context as GameObject);
            Undo.RegisterCreatedObjectUndo(go, "Create Pixel World");
            Selection.activeObject = go;
        }

        [MenuItem("GameObject/2D Object/Pixel Physics Emitter", false, 13)]
        private static void CreateEmitter(MenuCommand command)
        {
            var go = new GameObject("Pixel Emitter");
            go.AddComponent<PixelEmitter>();

            GameObjectUtility.SetParentAndAlign(go, command.context as GameObject);
            Undo.RegisterCreatedObjectUndo(go, "Create Pixel Emitter");
            Selection.activeObject = go;
        }
    }
}
