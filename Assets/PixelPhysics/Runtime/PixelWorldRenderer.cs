using System;
using UnityEngine;

namespace PixelPhysics
{
    /// <summary>
    /// Rysuje siatkę do Texture2D podpiętej pod SpriteRenderer. Przerysowywane są wyłącznie
    /// chunki, w których coś się ruszyło — przy osiadłym stosie koszt spada niemal do zera.
    /// </summary>
    public sealed class PixelWorldRenderer : IDisposable
    {
        private readonly PixelWorld _world;
        private readonly SpriteRenderer _target;
        private Texture2D _texture;
        private Color32[] _buffer;
        private Sprite _sprite;
        private Material _material;
        private bool _dirtyUpload;

        public Texture2D Texture => _texture;

        public PixelWorldRenderer(PixelWorld world, SpriteRenderer target, float pixelsPerUnit, bool unlit = true)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _target = target ?? throw new ArgumentNullException(nameof(target));

            _texture = new Texture2D(world.Width, world.Height, TextureFormat.RGBA32, false)
            {
                name = "PixelWorld",
                filterMode = FilterMode.Point,   // bez tego piksele rozmyją się w papkę
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };

            _buffer = new Color32[world.Width * world.Height];

            // Pivot w lewym dolnym rogu — komórka (0,0) siedzi dokładnie w transform.position,
            // dzięki czemu przeliczanie świata na komórki jest trywialne.
            _sprite = Sprite.Create(
                _texture,
                new Rect(0f, 0f, world.Width, world.Height),
                Vector2.zero,
                pixelsPerUnit,
                0,
                SpriteMeshType.FullRect);
            _sprite.name = "PixelWorld";
            _sprite.hideFlags = HideFlags.DontSave;

            _target.sprite = _sprite;

            if (unlit) ApplyUnlitMaterial();

            Refresh(true);
        }

        /// <summary>
        /// Podmienia materiał na wariant bez oświetlenia. Domyślny Sprite-Lit-Default przepuszcza
        /// siatkę przez światła 2D, więc bez lampy obejmującej całą siatkę część pikseli gaśnie,
        /// a te oświetlone i tak nie mają koloru zadanego przez materiał. Siatka niesie własne
        /// kolory, więc lepiej ją rysować 1:1 — to też oszczędza przebiegi świateł na Androidzie.
        /// </summary>
        private void ApplyUnlitMaterial()
        {
            _material = PixelSpriteMaterials.CreateUnlit("PixelWorldUnlit");
            if (_material == null) return;

            _target.sharedMaterial = _material;
        }

        public void Refresh(bool full = false)
        {
            for (int cy = 0; cy < _world.ChunksY; cy++)
            {
                for (int cx = 0; cx < _world.ChunksX; cx++)
                {
                    if (!full && !_world.NeedsRedraw(cx, cy)) continue;
                    RedrawChunk(cx, cy);
                    _world.ClearRedraw(cx, cy);
                    _dirtyUpload = true;
                }
            }

            if (!_dirtyUpload) return;

            _texture.SetPixelData(_buffer, 0);
            _texture.Apply(false, false);
            _dirtyUpload = false;
        }

        private void RedrawChunk(int cx, int cy)
        {
            int x0 = cx * PixelWorld.ChunkSize;
            int y0 = cy * PixelWorld.ChunkSize;
            int x1 = Mathf.Min(x0 + PixelWorld.ChunkSize, _world.Width);
            int y1 = Mathf.Min(y0 + PixelWorld.ChunkSize, _world.Height);

            for (int y = y0; y < y1; y++)
            {
                int row = y * _world.Width;
                for (int x = x0; x < x1; x++)
                {
                    _buffer[row + x] = Colorize(_world.GetCell(x, y));
                }
            }
        }

        /// <summary>Stały szum per-piksel — bez niego stos piasku jest jednolitą plamą koloru.</summary>
        private static Color32 Colorize(PixelCell cell)
        {
            if (cell.Material == 0) return new Color32(0, 0, 0, 0);

            PixelMaterialDef def = PixelMaterials.Get(cell.Material);
            if (def.ColorJitter == 0) return def.Color;

            int span = def.ColorJitter * 2 + 1;
            int offset = cell.ColorSeed % span - def.ColorJitter;

            return new Color32(
                (byte)Mathf.Clamp(def.Color.r + offset, 0, 255),
                (byte)Mathf.Clamp(def.Color.g + offset, 0, 255),
                (byte)Mathf.Clamp(def.Color.b + offset, 0, 255),
                def.Color.a);
        }

        public void Dispose()
        {
            if (_target != null && _target.sprite == _sprite) _target.sprite = null;

            DestroyAsset(_sprite);
            DestroyAsset(_texture);
            DestroyAsset(_material);

            _sprite = null;
            _texture = null;
            _material = null;
            _buffer = null;
        }

        private static void DestroyAsset(UnityEngine.Object obj)
        {
            if (obj == null) return;

            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}
