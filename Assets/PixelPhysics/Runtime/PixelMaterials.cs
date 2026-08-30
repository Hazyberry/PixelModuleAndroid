using UnityEngine;

namespace PixelPhysics
{
    /// <summary>Identyfikator materiału. Wartość jest zapisywana w komórce jako bajt.</summary>
    public enum MaterialId : byte
    {
        Empty  = 0,
        Stone  = 1,
        Sand   = 2,
        Gravel = 3,
        Water  = 4,
        Smoke  = 5,
    }

    /// <summary>Klasa zachowania decyduje, którą procedurą aktualizacji przechodzi komórka.</summary>
    public enum MaterialBehaviour : byte
    {
        Empty  = 0,
        Static = 1, // nie rusza się, blokuje inne
        Powder = 2, // spada, usypuje stożek (piasek, żwir)
        Liquid = 3, // spada i rozlewa się w poziomie
        Gas    = 4, // unosi się, ma czas życia
    }

    public struct PixelMaterialDef
    {
        public string Name;
        public MaterialBehaviour Behaviour;
        public Color32 Color;

        /// <summary>Maksymalne losowe odchylenie jasności piksela, w jednostkach kanału (0-255).</summary>
        public byte ColorJitter;

        /// <summary>Materiał o wyższej gęstości wypiera materiał o niższej (piasek tonie w wodzie).</summary>
        public float Density;

        /// <summary>Liquid: ile komórek w poziomie ciecz próbuje pokonać w jednym kroku.</summary>
        public int Dispersion;

        /// <summary>Powder: ile prędkości pionowej zostaje po ześlizgu po skosie (0-1). Niżej = bardziej stromy stos.</summary>
        public float SlideRetention;

        /// <summary>Gas: liczba kroków symulacji do zaniku. 0 = nieskończony.</summary>
        public ushort Lifetime;

        /// <summary>
        /// Powder: ziarno znika przy zetknięciu z cieczą zamiast w niej tonąć, oddając jej
        /// swój pęd jako bryzg. Wyłączone przywraca zwykłe tonięcie (patrz Relocate).
        /// </summary>
        public bool DissolvesInLiquid;

        /// <summary>
        /// Liquid: jaka część prędkości uderzenia zamienia się w prędkość skierowaną w górę.
        /// 0 = ciecz nie reaguje na uderzenia.
        /// </summary>
        public float SplashStrength;
    }

    public static class PixelMaterials
    {
        private static readonly PixelMaterialDef[] Defs =
        {
            new PixelMaterialDef
            {
                Name = "Empty", Behaviour = MaterialBehaviour.Empty,
                Color = new Color32(0, 0, 0, 0), Density = 0f,
            },
            new PixelMaterialDef
            {
                Name = "Stone", Behaviour = MaterialBehaviour.Static,
                Color = new Color32(112, 112, 120, 255), ColorJitter = 12, Density = 8f,
            },
            new PixelMaterialDef
            {
                Name = "Sand", Behaviour = MaterialBehaviour.Powder,
                Color = new Color32(194, 178, 128, 255), ColorJitter = 18,
                Density = 3f, SlideRetention = 0.45f, DissolvesInLiquid = true,
            },
            new PixelMaterialDef
            {
                Name = "Gravel", Behaviour = MaterialBehaviour.Powder,
                Color = new Color32(138, 130, 122, 255), ColorJitter = 22,
                Density = 4f, SlideRetention = 0.15f, // mniej ześlizgu = stromszy, bardziej "kamienisty" stos
            },
            new PixelMaterialDef
            {
                Name = "Water", Behaviour = MaterialBehaviour.Liquid,
                Color = new Color32(46, 108, 200, 255), ColorJitter = 10,
                Density = 1f, Dispersion = 5, SplashStrength = 0.45f,
            },
            new PixelMaterialDef
            {
                Name = "Smoke", Behaviour = MaterialBehaviour.Gas,
                Color = new Color32(92, 92, 98, 255), ColorJitter = 14,
                Density = 0.1f, Dispersion = 1, Lifetime = 420,
            },
        };

        public static int Count => Defs.Length;

        public static PixelMaterialDef Get(byte id)
        {
            return id < Defs.Length ? Defs[id] : Defs[0];
        }

        public static PixelMaterialDef Get(MaterialId id) => Get((byte)id);
    }
}
