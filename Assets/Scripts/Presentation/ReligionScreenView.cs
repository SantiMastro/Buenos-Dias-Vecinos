using System.Collections.Generic;
using BuenosDias.Config;
using BuenosDias.Gameplay;
using BuenosDias.Simulation;
using UnityEngine;

namespace BuenosDias.Presentation
{
    /// <summary>
    /// Los carteles de la pantalla de selección: el nombre de la religión, la
    /// línea que dice en qué te cambia la partida y, a la izquierda, la tabla con
    /// los tres mejores puntajes de esa religión.
    ///
    /// Sin esto la pantalla contestaba solo con el color de la camisa y la
    /// corbata, y **tres de las cinco religiones comparten camisa blanca**: se
    /// distinguían por unos pocos píxeles de corbata, y nada decía que los mormones
    /// caminan a 1.30 ni que los budistas tienen la aguja a 0.75. Se elegía a
    /// ciegas.
    ///
    /// La tabla de récords existe para que se sepa contra qué se juega ANTES de
    /// elegir: hasta ahora el récord de una religión se veía recién al terminarla.
    ///
    /// Se esconde sola fuera de la selección: escucha la etapa, nadie la prende.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ReligionScreenView : MonoBehaviour
    {
        [Header("Referencias")]
        [Tooltip("Quien elige. Se lee y se escucha; nunca se le pide nada.")]
        [SerializeField] private ReligionSelector selector;

        [Tooltip("Dueño de la partida. De acá sale si todavía se está eligiendo.")]
        [SerializeField] private RunDirector runDirector;

        [Tooltip("Cartel del nombre. Va en grande.")]
        [SerializeField] private TextLabel nameLabel;

        [Tooltip("Cartel del trueque. Va chico, debajo del nombre.")]
        [SerializeField] private TextLabel taglineLabel;

        [Header("Tabla de récords")]
        [Tooltip("Perillas de la tabla: archivo, largo de iniciales y qué religiones " +
                 "juegan por récord. La misma que usa la tabla del final.")]
        [SerializeField] private HighscoreConfig highscoreConfig;

        [Tooltip("Fondo rectangular de la tabla, a la izquierda de la pantalla.")]
        [SerializeField] private SpriteRenderer recordsPanel;

        [Tooltip("Título de la tabla.")]
        [SerializeField] private TextLabel recordsTitleLabel;

        [Tooltip("Los puestos, de arriba hacia abajo. Se muestran tantos como haya acá (3).")]
        [SerializeField] private List<TextLabel> recordRows = new List<TextLabel>();

        [SerializeField] private string recordsTitle = "RÉCORDS";

        [Tooltip("Lo que dice el título con una religión que no juega por récord.")]
        [SerializeField] private string noRecordTitle = "SIN RÉCORD";

        [Tooltip("Tamaño del fondo, en píxeles de juego.")]
        [SerializeField] private Vector2Int recordsPanelSizePixels = new Vector2Int(92, 46);

        [Header("Colores de la tabla")]
        [Tooltip("Puestos con dueño. #F3ECE0 de la paleta.")]
        [SerializeField] private Color inkColor = new Color32(0xF3, 0xEC, 0xE0, 0xFF);

        [Tooltip("Título y fila resaltada por el barrido. El naranja de la tabla final.")]
        [SerializeField] private Color highlightColor = new Color32(0xFF, 0x9A, 0x5B, 0xFF);

        [Tooltip("Puestos vacíos.")]
        [SerializeField] private Color emptyColor = new Color32(0x6F, 0x8A, 0x5E, 0xFF);

        [Tooltip("Fondo. El mismo violeta translúcido que la tabla final.")]
        [SerializeField] private Color panelColor = new Color(0.1137f, 0.0863f, 0.2196f, 0.82f);

        [Header("Barrido")]
        [Tooltip("Segundos quieto en una religión hasta que el resaltado recorre la " +
                 "tabla. Se repite cada tanto mientras no se cambie de religión.")]
        [SerializeField, Min(0.1f)] private float sweepDelaySeconds = 3f;

        [Tooltip("Segundos que queda resaltada cada fila del barrido.")]
        [SerializeField, Min(0.05f)] private float sweepStepSeconds = 0.6f;

        [Tooltip("Píxeles que se corre hacia la derecha la fila resaltada, en el " +
                 "medio de su turno. Va y vuelve: se nota que el resaltado pasa.")]
        [SerializeField, Range(0, 12)] private int sweepNudgePixels = 5;

        private HighscoreSave save;
        private Sprite panelSprite;
        private bool choosing;
        private bool hasRecords;
        private float dwell;
        private int litRow = -1;
        private readonly List<bool> rowFilled = new List<bool>();
        private readonly List<Vector3> rowRest = new List<Vector3>();

        private bool HasRecordsTable =>
            highscoreConfig != null && recordsPanel != null && recordsTitleLabel != null
            && recordRows.Count > 0 && !recordRows.Contains(null);

        private void OnEnable()
        {
            if (selector != null) selector.Changed += Show;
            if (runDirector != null) runDirector.PhaseChanged += OnPhaseChanged;
        }

        private void OnDisable()
        {
            if (selector != null) selector.Changed -= Show;
            if (runDirector != null) runDirector.PhaseChanged -= OnPhaseChanged;
        }

        private void OnDestroy() => SolidSprite.Dispose(panelSprite);

        /// <summary>
        /// La primera escritura va en Start: el selector arma su catálogo en Awake
        /// y el orden de Awake entre dos GameObjects no está definido. Unity sí
        /// garantiza que todos los Awake corren antes que cualquier Start.
        ///
        /// El archivo de récords se lee una sola vez: reiniciar recarga la escena,
        /// así que el récord recién guardado ya se ve en la selección siguiente.
        /// </summary>
        private void Start()
        {
            if (!ValidateSetup()) { enabled = false; return; }

            if (HasRecordsTable) PrepareRecords();

            Show(selector.Selected);
            OnPhaseChanged(runDirector.Phase);
        }

        private void PrepareRecords()
        {
            save = new HighscoreStore(Application.persistentDataPath, highscoreConfig.FileName).Load();

            panelSprite = SolidSprite.Create(Color.white, ProjectConstants.PixelsPerUnit);
            recordsPanel.sprite = panelSprite;
            recordsPanel.drawMode = SpriteDrawMode.Tiled;
            recordsPanel.color = panelColor;
            recordsPanel.size = new Vector2(
                ProjectConstants.ToUnits(recordsPanelSizePixels.x),
                ProjectConstants.ToUnits(recordsPanelSizePixels.y));

            recordsTitleLabel.SetInkColor(highlightColor);

            rowRest.Clear();
            foreach (TextLabel row in recordRows) rowRest.Add(row.transform.localPosition);
        }

        private void OnPhaseChanged(RunPhase phase)
        {
            choosing = phase == RunPhase.Seleccion;
            nameLabel.gameObject.SetActive(choosing);
            taglineLabel.gameObject.SetActive(choosing);

            if (!HasRecordsTable) return;

            recordsPanel.enabled = choosing;
            SetActive(recordsTitleLabel, choosing);
            foreach (TextLabel row in recordRows) SetActive(row, choosing && hasRecords);
        }

        private void Show(ReligionDefinition religion)
        {
            if (religion == null) return;

            nameLabel.SetText(religion.DisplayName);
            taglineLabel.SetText(religion.Tagline);

            if (HasRecordsTable && save != null) DrawRecords(religion);
        }

        /// <summary>
        /// Llena la tabla con la religión resaltada y reinicia el conteo del barrido:
        /// cambiar de religión es dejar de estar "quieto".
        /// </summary>
        private void DrawRecords(ReligionDefinition religion)
        {
            dwell = 0f;
            litRow = -1;
            for (int i = 0; i < recordRows.Count; i++) Nudge(i, 0);

            hasRecords = highscoreConfig.AppliesTo(religion);
            recordsTitleLabel.SetText(hasRecords ? recordsTitle : noRecordTitle);

            IReadOnlyList<HighscoreEntry> entries = save.EntriesFor(HighscoreConfig.KeyFor(religion));
            int width = highscoreConfig.InitialsLength;

            rowFilled.Clear();
            for (int i = 0; i < recordRows.Count; i++)
            {
                bool filled = hasRecords && entries != null && i < entries.Count;
                rowFilled.Add(filled);

                recordRows[i].SetText(filled
                    ? HighscoreView.RowText(i, entries[i], width)
                    : HighscoreView.EmptyRowText(i, width));
                recordRows[i].SetInkColor(filled ? inkColor : emptyColor);
                SetActive(recordRows[i], choosing && hasRecords);
            }
        }

        /// <summary>
        /// El barrido: quieto <see cref="sweepDelaySeconds"/> en una religión, el
        /// resaltado baja del puesto 1 al último, una fila por vez, y vuelve a
        /// esperar. La fila resaltada además se corre unos píxeles a la derecha y
        /// vuelve, en escalones de píxel entero. El color se pinta solo cuando
        /// cambia la fila, no cada cuadro.
        ///
        /// Corre con tiempo sin escalar, como el resto de la selección.
        /// </summary>
        private void Update()
        {
            if (!choosing || !hasRecords || !HasRecordsTable) return;

            dwell += Time.unscaledDeltaTime;

            int lit = -1;
            float phase = 0f;
            if (dwell >= sweepDelaySeconds)
            {
                float step = (dwell - sweepDelaySeconds) / sweepStepSeconds;
                lit = Mathf.FloorToInt(step);
                phase = step - lit;
                if (lit >= recordRows.Count) { lit = -1; dwell = 0f; }
            }

            if (lit >= 0) Nudge(lit, Mathf.RoundToInt(Mathf.Sin(phase * Mathf.PI) * sweepNudgePixels));

            if (lit == litRow) return;

            if (litRow >= 0) { PaintRow(litRow, false); Nudge(litRow, 0); }
            if (lit >= 0) PaintRow(lit, true);
            litRow = lit;
        }

        /// <summary>Corre la fila <paramref name="pixels"/> a la derecha de su lugar, pegada a la grilla.</summary>
        private void Nudge(int index, int pixels)
        {
            if (index < 0 || index >= recordRows.Count || index >= rowRest.Count) return;

            recordRows[index].transform.localPosition =
                rowRest[index] + new Vector3(ProjectConstants.ToUnits(pixels), 0f, 0f);
        }

        private void PaintRow(int index, bool lit)
        {
            if (index < 0 || index >= recordRows.Count) return;

            bool filled = index < rowFilled.Count && rowFilled[index];
            recordRows[index].SetInkColor(lit ? highlightColor : filled ? inkColor : emptyColor);
        }

        private static void SetActive(TextLabel label, bool active)
        {
            if (label.gameObject.activeSelf != active) label.gameObject.SetActive(active);
        }

        private bool ValidateSetup()
        {
            if (selector != null && runDirector != null
                && nameLabel != null && taglineLabel != null)
            {
                if (!HasRecordsTable)
                    Debug.LogWarning(
                        $"[ReligionScreenView] '{name}': la tabla de récords no está " +
                        "cableada (config, panel, título o puestos). La selección anda " +
                        "igual, sin la tabla.", this);
                return true;
            }

            Debug.LogError(
                $"[ReligionScreenView] '{name}' tiene referencias sin asignar " +
                "(selector, partida, cartel de nombre o cartel de trueque).", this);
            return false;
        }
    }
}
