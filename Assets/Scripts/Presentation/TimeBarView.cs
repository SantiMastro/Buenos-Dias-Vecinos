using BuenosDias.Config;
using BuenosDias.Gameplay;
using BuenosDias.Simulation;
using UnityEngine;

namespace BuenosDias.Presentation
{
    /// <summary>
    /// La barra de lo que queda de día.
    ///
    /// Se dibuja con <c>SpriteRenderer.size</c> y NO con escala: escalar en pixel
    /// art rompe la grilla, y una barra que se vacía cambiaría de escala en cada
    /// cuadro. Con <c>size</c> lo que cambia es la malla y el texel sigue midiendo
    /// un píxel. El ancho se redondea a píxeles enteros por el mismo motivo.
    ///
    /// ⚠️ La altura se recalcula cada cuadro desde <c>orthographicSize</c> en vez
    /// de dejarse fija en el prefab: la Pixel Perfect Camera CAMBIA el tamaño
    /// ortográfico en runtime según la ventana —se midió 3.688 donde el diseño dice
    /// 3.375— y una barra con offset fijo se despega del borde de pantalla en
    /// cuanto la ventana no tiene la relación de referencia.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TimeBarView : MonoBehaviour
    {
        [Header("Referencias")]
        [Tooltip("De dónde sale cuánto queda. Se lee; nunca se le pide nada.")]
        [SerializeField] private DayDirector director;

        [Tooltip("Dueño de la partida. La barra se esconde sola fuera del día: un " +
                 "reloj lleno mientras se elige religión anunciaría un tiempo que " +
                 "todavía no está corriendo.")]
        [SerializeField] private RunDirector runDirector;

        [Tooltip("Asset raíz de balance: duración del día y umbral de alarma.")]
        [SerializeField] private GameConfig gameConfig;

        [Tooltip("Cámara a cuyo borde superior se ancla la barra.")]
        [SerializeField] private Camera targetCamera;

        [Tooltip("Fondo de la barra, el riel que se ve al vaciarse.")]
        [SerializeField] private SpriteRenderer track;

        [Tooltip("Relleno, lo que queda de día.")]
        [SerializeField] private SpriteRenderer fill;

        [Tooltip("Marco de la barra, con el interior transparente. Va ENCIMA del " +
                 "relleno: el relleno llena el hueco y el marco le dibuja el borde.")]
        [SerializeField] private SpriteRenderer frame;

        [Tooltip("Sol, en la punta izquierda: el día empieza lleno.")]
        [SerializeField] private SpriteRenderer sunIcon;

        [Tooltip("Luna, en la punta derecha: hacia donde se vacía.")]
        [SerializeField] private SpriteRenderer moonIcon;

        [Header("Medidas, en píxeles")]
        [Tooltip("Ancho del RELLENO, que es el interior del marco y no el marco. " +
                 "El marco mide 128×12 y su hueco 124×8.")]
        [SerializeField, Min(8f)] private float widthPixels = 124f;

        [Tooltip("Alto del relleno. También es el interior del marco, no el marco.")]
        [SerializeField, Min(1f)] private float heightPixels = 8f;

        [Tooltip("Separación entre el borde superior de la pantalla y el relleno. " +
                 "⚠ El marco sobresale 2 px por arriba, porque el que se ancla es " +
                 "el relleno y el marco es más alto que su propio hueco.")]
        [SerializeField, Min(0f)] private float marginTopPixels = 7f;

        [Header("Colores")]
        [Tooltip("Relleno normal. Hueso #F3ECE0 de la paleta.")]
        [SerializeField] private Color fillColor = new Color32(0xF3, 0xEC, 0xE0, 0xFF);

        [Tooltip("Relleno cuando queda poco. Rojo #A8455A de la paleta.")]
        [SerializeField] private Color warningColor = new Color32(0xA8, 0x45, 0x5A, 0xFF);

        [Tooltip("Parpadeos por segundo cuando queda poco tiempo.")]
        [SerializeField, Range(0.5f, 12f)] private float blinkHertz = 2.5f;

        [Header("Ganar tiempo (estilo corazones de Zelda)")]
        [Tooltip("Color del bloque que se gana: aparece VACÍO en gris y después el " +
                 "relleno lo va llenando.")]
        [SerializeField] private Color gainBlockColor = new Color32(0x8E, 0x89, 0xA6, 0xFF);

        [Tooltip("Columna brillante en la punta del relleno mientras llena el bloque.")]
        [SerializeField] private Color gainEdgeColor = new Color32(0xFF, 0xF6, 0xC8, 0xFF);

        [Tooltip("Segundos que el bloque gris se queda vacío antes de empezar a llenarse.")]
        [SerializeField, Min(0f)] private float gainHoldSeconds = 0.3f;

        [Tooltip("Segundos que tarda el relleno en llenar el bloque gris.")]
        [SerializeField, Min(0.05f)] private float gainFillSeconds = 0.8f;

        [Tooltip("De a cuántos píxeles avanza el relleno: escalones, como los " +
                 "cuartos de corazón. 1 = continuo.")]
        [SerializeField, Range(1, 8)] private int gainStepPixels = 2;

        [Header("Perder tiempo")]
        [Tooltip("Color del tramo que se pierde: queda marcado y después se vacía.")]
        [SerializeField] private Color lossBlockColor = new Color32(0xA8, 0x45, 0x5A, 0xFF);

        [Tooltip("Segundos que el tramo perdido se queda marcado antes de vaciarse.")]
        [SerializeField, Min(0f)] private float lossHoldSeconds = 0.35f;

        [Tooltip("Segundos que tarda el tramo perdido en vaciarse.")]
        [SerializeField, Min(0.05f)] private float lossDrainSeconds = 0.5f;

        private enum BarAnimation { Ninguna, Gana, Pierde }

        private Sprite pixel;
        private Sprite pixelFromLeft;
        private SpriteRenderer block;
        private SpriteRenderer edge;

        private BarAnimation barAnimation;
        private float animationTime;
        private float shownSeconds;
        private float fromSeconds;
        private float ghostSeconds;

        private void Awake()
        {
            if (!ValidateSetup()) { enabled = false; return; }

            // Un solo sprite blanco para las dos piezas: el color lo pone cada
            // renderer, así no hacen falta dos texturas idénticas.
            pixel = SolidSprite.Create(Color.white, ProjectConstants.PixelsPerUnit);

            // El relleno lleva el pivot en el borde IZQUIERDO: así su transform
            // queda siempre en un píxel entero y lo único que cambia es el ancho.
            // Con el pivot al centro, un ancho impar dejaba el centro en medio
            // píxel, la Pixel Perfect Camera lo redondeaba para un lado o el otro
            // según el cuadro y el borde de la barra parpadeaba de ida y vuelta.
            pixelFromLeft = SolidSprite.Create(
                Color.white, ProjectConstants.PixelsPerUnit, 4, new Vector2(0f, 0.5f));
            Dress(track, pixel);
            Dress(fill, pixelFromLeft);

            // El bloque y la punta van en el MISMO orden que el relleno y nunca se le
            // superponen: cada uno ocupa su propio tramo de píxeles, así que no
            // depende de cómo Unity desempate dos sprites del mismo orden.
            block = Segment("Bloque de tiempo");
            edge = Segment("Punta del relleno");
            edge.color = gainEdgeColor;
        }

        private void OnEnable()
        {
            if (director != null) director.TimeAdjusted += OnTimeAdjusted;
        }

        private void OnDisable()
        {
            if (director != null) director.TimeAdjusted -= OnTimeAdjusted;
        }

        private void OnDestroy()
        {
            SolidSprite.Dispose(pixel);
            SolidSprite.Dispose(pixelFromLeft);
        }

        private SpriteRenderer Segment(string label)
        {
            var go = new GameObject(label);
            go.transform.SetParent(fill.transform.parent, false);
            go.transform.localPosition = fill.transform.localPosition;

            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sharedMaterial = fill.sharedMaterial;
            renderer.sortingLayerID = fill.sortingLayerID;
            renderer.sortingOrder = fill.sortingOrder;
            Dress(renderer, pixelFromLeft);
            renderer.enabled = false;
            return renderer;
        }

        /// <summary>
        /// Una puerta movió el reloj de golpe. Se parte de lo que la barra MUESTRA,
        /// no del reloj: si llega otra puerta en medio de una animación, la nueva
        /// arranca desde donde iba la anterior y no salta.
        /// </summary>
        private void OnTimeAdjusted(float delta)
        {
            animationTime = 0f;

            if (delta > 0f)
            {
                barAnimation = BarAnimation.Gana;
                fromSeconds = shownSeconds;
                return;
            }

            ghostSeconds = barAnimation == BarAnimation.Pierde
                ? Mathf.Max(ghostSeconds, shownSeconds)
                : shownSeconds;
            barAnimation = BarAnimation.Pierde;
        }

        private void Dress(SpriteRenderer renderer, Sprite sprite)
        {
            renderer.sprite = sprite;
            renderer.drawMode = SpriteDrawMode.Tiled;
        }

        /// <summary>
        /// En LateUpdate para leer el reloj que ya avanzó este cuadro. Al revés, la
        /// barra iría siempre un cuadro atrasada respecto del cielo.
        /// </summary>
        private void LateUpdate()
        {
            bool playing = runDirector.Phase == RunPhase.Jugando;
            track.enabled = playing;
            fill.enabled = playing;
            Show(frame, playing);
            Show(sunIcon, playing);
            Show(moonIcon, playing);
            if (!playing)
            {
                block.enabled = false;
                edge.enabled = false;
                return;
            }

            AnchorToTop();
            track.size = Units(widthPixels, heightPixels);

            float remaining = director.Remaining;
            animationTime += Time.deltaTime;

            // A píxeles ENTEROS: media barra de píxel no existe en esta grilla.
            int filled;
            switch (barAnimation)
            {
                case BarAnimation.Gana: filled = AnimateGain(remaining); break;
                case BarAnimation.Pierde: filled = AnimateLoss(remaining); break;
                default:
                    shownSeconds = remaining;
                    filled = PixelsFor(remaining);
                    block.enabled = false;
                    edge.enabled = false;
                    break;
            }

            fill.size = Units(filled, heightPixels);

            // El relleno nace en el borde izquierdo del riel y se vacía desde la
            // derecha: como el pivot está a la izquierda, alcanza con dejarlo
            // fijo en ese borde y cambiarle el ancho.
            fill.transform.localPosition = new Vector3(
                Units(-widthPixels * 0.5f, 0f).x, 0f, 0f);

            fill.color = ColorNow();
        }

        /// <summary>
        /// Como los corazones de Zelda: el tramo ganado aparece VACÍO, en gris, se
        /// queda un instante para que se lea cuánto se ganó y después el relleno lo
        /// llena de a escalones, con una columna brillante en la punta.
        ///
        /// El destino es el reloj de AHORA, no el de cuando se ganó: si el día
        /// sigue corriendo mientras se llena, el bloque se achica con él y la barra
        /// nunca muestra tiempo que ya no hay.
        /// </summary>
        private int AnimateGain(float remaining)
        {
            int fromPx = Mathf.Min(PixelsFor(fromSeconds), PixelsFor(remaining));
            int targetPx = PixelsFor(remaining);

            float t = (animationTime - gainHoldSeconds) / gainFillSeconds;
            if (t >= 1f || targetPx <= fromPx)
            {
                barAnimation = BarAnimation.Ninguna;
                shownSeconds = remaining;
                block.enabled = false;
                edge.enabled = false;
                return targetPx;
            }

            int filledPx = fromPx;
            bool filling = t > 0f;
            if (filling)
            {
                // Arranca rápido y se asienta al final: se lee como que "carga".
                float eased = 1f - (1f - t) * (1f - t);
                int step = Mathf.Max(1, gainStepPixels);
                int gained = Mathf.FloorToInt((targetPx - fromPx) * eased / step) * step;
                filledPx = Mathf.Min(targetPx, fromPx + gained);
            }

            shownSeconds = Mathf.Lerp(0f, gameConfig.DayDurationSeconds, filledPx / Mathf.Max(1f, widthPixels));

            int edgeWidth = filling && filledPx < targetPx ? 1 : 0;
            Place(edge, filledPx, edgeWidth);

            block.color = gainBlockColor;
            Place(block, filledPx + edgeWidth, targetPx - filledPx - edgeWidth);
            return filledPx;
        }

        /// <summary>
        /// El tramo perdido no desaparece de golpe: queda marcado en rojo un
        /// instante y después se vacía hacia el relleno, para que se vea cuánto
        /// costó la puerta.
        /// </summary>
        private int AnimateLoss(float remaining)
        {
            shownSeconds = remaining;
            int filledPx = PixelsFor(remaining);
            edge.enabled = false;

            float t = Mathf.Clamp01((animationTime - lossHoldSeconds) / lossDrainSeconds);
            int ghostPx = Mathf.RoundToInt(Mathf.Lerp(PixelsFor(ghostSeconds), filledPx, t));

            if (t >= 1f || ghostPx <= filledPx)
            {
                barAnimation = BarAnimation.Ninguna;
                block.enabled = false;
                return filledPx;
            }

            block.color = lossBlockColor;
            Place(block, filledPx, ghostPx - filledPx);
            return filledPx;
        }

        private int PixelsFor(float seconds)
        {
            float fraction = Mathf.Clamp01(seconds / Mathf.Max(1f, gameConfig.DayDurationSeconds));
            return Mathf.RoundToInt(widthPixels * fraction);
        }

        /// <summary>Coloca un tramo por su borde izquierdo, en píxeles desde el inicio del riel.</summary>
        private void Place(SpriteRenderer segment, int startPixels, int widthPx)
        {
            if (widthPx <= 0)
            {
                segment.enabled = false;
                return;
            }

            segment.enabled = true;
            segment.size = Units(widthPx, heightPixels);
            segment.transform.localPosition = new Vector3(
                Units(-widthPixels * 0.5f + startPixels, 0f).x, 0f, 0f);
        }

        /// <summary>
        /// El marco, el sol y la luna son OPCIONALES a propósito.
        ///
        /// Es una decisión de polaridad: si fueran obligatorios,
        /// <see cref="ValidateSetup"/> apagaría la barra entera —que es información
        /// de juego— por culpa de una decoración que falta. Al revés, lo peor que
        /// pasa es que la barra se vea pelada.
        ///
        /// Sus posiciones viven en el transform de cada hijo y no acá: son fijas
        /// respecto de la barra, así que recalcularlas cada cuadro sería inventar
        /// números que ya están en la escena.
        /// </summary>
        private static void Show(SpriteRenderer renderer, bool visible)
        {
            if (renderer != null) renderer.enabled = visible;
        }

        private void AnchorToTop()
        {
            float half = heightPixels * 0.5f;
            float y = targetCamera.orthographicSize
                      - ProjectConstants.ToUnits(marginTopPixels + half);

            Vector3 local = transform.localPosition;
            transform.localPosition = new Vector3(local.x, y, local.z);
        }

        /// <summary>
        /// El parpadeo es una onda cuadrada y no un desvanecido: un fundido suave
        /// entre dos colores inventa tonos que no están en la paleta, y encima se
        /// lee peor de reojo, que es como se mira una barra de tiempo.
        /// </summary>
        private Color ColorNow()
        {
            if (director.Remaining > gameConfig.DayCycle.LowTimeWarningSeconds)
                return fillColor;

            bool on = Mathf.Repeat(Time.unscaledTime * blinkHertz, 1f) < 0.5f;
            return on ? warningColor : fillColor;
        }

        private static Vector2 Units(float widthPixels, float heightPixels)
        {
            return new Vector2(
                ProjectConstants.ToUnits(widthPixels), ProjectConstants.ToUnits(heightPixels));
        }

        private bool ValidateSetup()
        {
            if (director != null && runDirector != null && gameConfig != null
                && gameConfig.DayCycle != null && targetCamera != null
                && track != null && fill != null) return true;

            Debug.LogError(
                $"[TimeBarView] '{name}' tiene referencias sin asignar " +
                "(director, partida, GameConfig, cámara, riel o relleno).", this);
            return false;
        }
    }
}
