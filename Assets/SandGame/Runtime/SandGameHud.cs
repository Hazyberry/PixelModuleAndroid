using UnityEngine;

namespace SandGame
{
    /// <summary>
    /// Tymczasowy podgląd stanu rozgrywki na OnGUI — życia, zapas piasku, przycisk Play.
    /// Świadomie nie jest to docelowy interfejs: ma tylko pozwolić przeklikać poziom w Edytorze,
    /// zanim powstanie prawdziwy UI. Do wyrzucenia, gdy przyjdzie warstwa Canvas.
    /// </summary>
    [RequireComponent(typeof(SandGameController))]
    [AddComponentMenu("Sand Game/Sand Game HUD (debug)")]
    public sealed class SandGameHud : MonoBehaviour
    {
        [SerializeField] private int fontSize = 22;

        private SandGameController _game;
        private GUIStyle _style;

        private void Awake() => _game = GetComponent<SandGameController>();

        private void OnGUI()
        {
            if (_game == null) return;

            _style ??= new GUIStyle(GUI.skin.label) { fontSize = fontSize, fontStyle = FontStyle.Bold };
            _style.fontSize = fontSize;

            float pad = 12f;
            float lineHeight = fontSize * 1.5f;
            var rect = new Rect(pad, pad, Screen.width - pad * 2f, lineHeight);

            _style.normal.textColor = Color.white;
            GUI.Label(rect, $"Życia: {_game.Lives}", _style);

            rect.y += lineHeight;
            GUI.Label(rect, $"Piasek: {_game.SandRemaining} / {_game.SandBudget}", _style);

            rect.y += lineHeight;
            GUI.Label(rect, $"Przeciekło ziaren: {_game.LeakedGrains}", _style);

            rect.y += lineHeight;
            _style.normal.textColor = _game.State switch
            {
                SandGameController.GameState.Won => new Color(0.4f, 1f, 0.5f),
                SandGameController.GameState.Lost => new Color(1f, 0.45f, 0.4f),
                _ => Color.white,
            };
            GUI.Label(rect, $"Stan: {_game.State}", _style);

            var button = new Rect(pad, rect.y + lineHeight, 180f, lineHeight * 1.4f);

            if (_game.State == SandGameController.GameState.Building)
            {
                if (GUI.Button(button, "PLAY")) _game.Play();
            }
            else if (_game.State != SandGameController.GameState.Running)
            {
                if (GUI.Button(button, "RESTART")) _game.Restart();
            }
        }
    }
}
