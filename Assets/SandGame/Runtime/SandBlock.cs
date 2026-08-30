using UnityEngine;
using PixelPhysics;

namespace SandGame
{
    /// <summary>
    /// Kwadratowy klocek wstemplowany w siatkę jako materiał stały — piasek się o niego rozbija.
    /// Kolizja bierze się stąd, że klocek JEST komórkami siatki; solver nie musi o nim nic wiedzieć.
    /// </summary>
    [AddComponentMenu("Sand Game/Sand Block")]
    public sealed class SandBlock : SandGridElement
    {
        [SerializeField] private MaterialId material = MaterialId.Stone;

        [Tooltip("Klocek z puli gracza: układany przed startem, kasowany przy restarcie poziomu. " +
                 "Wyłączone = stały element mapy.")]
        [SerializeField] private bool playerPlaced;

        public bool PlayerPlaced => playerPlaced;

        protected override Color GizmoColor => playerPlaced
            ? new Color(1f, 0.75f, 0.2f, 0.9f)
            : new Color(0.7f, 0.7f, 0.75f, 0.9f);

        /// <summary>Wstemplowuje klocek w siatkę. Woła to kontroler przy budowie poziomu.</summary>
        public void Stamp()
        {
            if (world == null || world.World == null) return;

            RectInt r = GetCellRect();
            world.World.FillRect(r.xMin, r.yMin, r.width, r.height, material);
        }

        /// <summary>Wymazuje klocek z siatki — potrzebne, gdy gracz przesuwa swoją pomoc przed startem.</summary>
        public void Erase()
        {
            if (world == null || world.World == null) return;

            RectInt r = GetCellRect();
            world.World.RemoveMaterialInRect(material, r.xMin, r.yMin, r.width, r.height);
        }
    }
}
