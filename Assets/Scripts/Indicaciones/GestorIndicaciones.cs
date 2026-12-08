using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Categorías de indicaciones visuales mostradas al jugador.
/// </summary>
public enum TipoIndicacion
{
    Informativa = 0,
    InstruccionControl = 1,
    MisionCumplida = 2,
    Advertencia = 3,
    PeligroCritico = 4
}

/// <summary>
/// Estrategia polimórfica para dar formato y prioridad a cada tipo de indicación en el HUD.
/// </summary>
public abstract class EstiloIndicacionBase
{
    public abstract int Prioridad { get; }
    public abstract Color ColorFondo { get; }
    public abstract Color ColorTexto { get; }
    public abstract string Prefijo { get; }

    public virtual string FormatearMensaje(string mensaje)
    {
        return string.IsNullOrEmpty(Prefijo) ? mensaje : $"{Prefijo} {mensaje}";
    }
}

public class EstiloIndicacionInformativa : EstiloIndicacionBase
{
    public override int Prioridad => 1;
    public override Color ColorFondo => new Color(0.08f, 0.14f, 0.22f, 0.86f);
    public override Color ColorTexto => new Color(0.92f, 0.96f, 1f, 1f);
    public override string Prefijo => "[INFO]";
}

public class EstiloIndicacionControl : EstiloIndicacionBase
{
    public override int Prioridad => 2;
    public override Color ColorFondo => new Color(0.12f, 0.20f, 0.28f, 0.88f);
    public override Color ColorTexto => new Color(0.75f, 0.92f, 1f, 1f);
    public override string Prefijo => "[GUÍA]";
}

public class EstiloIndicacionMision : EstiloIndicacionBase
{
    public override int Prioridad => 3;
    public override Color ColorFondo => new Color(0.07f, 0.32f, 0.16f, 0.90f);
    public override Color ColorTexto => new Color(0.80f, 1f, 0.85f, 1f);
    public override string Prefijo => "[MISIÓN]";
}

public class EstiloIndicacionAdvertencia : EstiloIndicacionBase
{
    public override int Prioridad => 4;
    public override Color ColorFondo => new Color(0.42f, 0.26f, 0.04f, 0.92f);
    public override Color ColorTexto => new Color(1f, 0.92f, 0.65f, 1f);
    public override string Prefijo => "[ALERTA]";
}

public class EstiloIndicacionPeligro : EstiloIndicacionBase
{
    public override int Prioridad => 5;
    public override Color ColorFondo => new Color(0.50f, 0.07f, 0.07f, 0.94f);
    public override Color ColorTexto => new Color(1f, 0.88f, 0.88f, 1f);
    public override string Prefijo => "[PELIGRO]";
}

/// <summary>
/// Gestor central y modular de indicaciones, avisos de emergencia, prompt de interacción [E],
/// estado del jugador (estamina, postura, extintor) y lista de misiones en tiempo real.
/// Si no existen elementos UI asignados en la escena, construye automáticamente un HUD limpio en tiempo de ejecución.
/// </summary>
public class GestorIndicaciones : MonoBehaviour
{
    public static GestorIndicaciones Instancia { get; private set; }

    /// <summary>Si es true, <see cref="HUDSupervivencia"/> dibuja todo y el Canvas propio queda oculto.</summary>
    public static bool HUDExterno;

    public string BannerMensaje { get; private set; }
    public TipoIndicacion BannerTipo { get; private set; }
    public float BannerRestante => tiempoRestanteBanner;
    public float BannerDuracion { get; private set; } = 1f;
    public string PromptActual { get; private set; }

    [Header("Referencias UI Opcionales (se autogeneran si faltan)")]
    [SerializeField] Canvas canvasHUD;
    [SerializeField] Image panelBanner;
    [SerializeField] Text textoBanner;
    [SerializeField] Text textoPromptInteraccion;
    [SerializeField] Text textoMisionesYEstado;
    [SerializeField] Text textoEstadoJugador;
    [SerializeField] Slider barraEstaminaUI;
    [SerializeField] bool crearHUDAutomaticamente = true;

    [Header("Indicaciones Iniciales")]
    [SerializeField] bool mostrarControlesAlInicio = true;
    [SerializeField] string mensajeInicial =
        "Simulacro FICCT: Camina [WASD], Corre [Shift], Agáchate [Ctrl/C], Interactúa [E].";

    readonly Dictionary<TipoIndicacion, EstiloIndicacionBase> estilos = new Dictionary<TipoIndicacion, EstiloIndicacionBase>();
    ControladorPrimeraPersona jugadorControlador;
    ControladorExtintor jugadorExtintor;

    float tiempoRestanteBanner;
    int prioridadActualBanner;
    Font fuenteBase;

    public static GestorIndicaciones ObtenerOCrear()
    {
        if (Instancia != null)
        {
            return Instancia;
        }

        Instancia = FindAnyObjectByType<GestorIndicaciones>();
        if (Instancia == null)
        {
            GameObject go = new GameObject("GestorIndicaciones_HUD");
            Instancia = go.AddComponent<GestorIndicaciones>();
        }
        return Instancia;
    }

    void Awake()
    {
        if (Instancia != null && Instancia != this)
        {
            Destroy(gameObject);
            return;
        }

        Instancia = this;
        RegistrarEstilosPolimorficos();

        if (crearHUDAutomaticamente)
        {
            AsegurarComponentesHUD();
        }
    }

    void Start()
    {
        BuscarReferenciasJugador();

        if (mostrarControlesAlInicio && !string.IsNullOrEmpty(mensajeInicial))
        {
            MostrarIndicacion(mensajeInicial, TipoIndicacion.InstruccionControl, 6f);
        }
    }

    void RegistrarEstilosPolimorficos()
    {
        estilos[TipoIndicacion.Informativa] = new EstiloIndicacionInformativa();
        estilos[TipoIndicacion.InstruccionControl] = new EstiloIndicacionControl();
        estilos[TipoIndicacion.MisionCumplida] = new EstiloIndicacionMision();
        estilos[TipoIndicacion.Advertencia] = new EstiloIndicacionAdvertencia();
        estilos[TipoIndicacion.PeligroCritico] = new EstiloIndicacionPeligro();
    }

    public void RegistrarEstiloPersonalizado(TipoIndicacion tipo, EstiloIndicacionBase estilo)
    {
        if (estilo != null)
        {
            estilos[tipo] = estilo;
        }
    }

    void Update()
    {
        if (HUDExterno && canvasHUD != null && canvasHUD.enabled) canvasHUD.enabled = false;
        ActualizarTemporizadorBanner();
        ActualizarPanelJugador();
        ActualizarPanelMisiones();
    }

    /// <summary>
    /// Muestra una indicación destacada respetando prioridades polimórficas.
    /// </summary>
    /// <summary>Si está activo, no se muestran carteles de avisos (el juego se entiende sin ellos).</summary>
    public static bool Silencio;

    public void MostrarIndicacion(string mensaje, TipoIndicacion tipo = TipoIndicacion.Informativa, float duracion = 4f)
    {
        if (Silencio || string.IsNullOrWhiteSpace(mensaje))
        {
            return;
        }

        AsegurarComponentesHUD();

        if (!estilos.TryGetValue(tipo, out EstiloIndicacionBase estilo))
        {
            estilo = estilos[TipoIndicacion.Informativa];
        }

        // No sobrescribe una alerta crítica activa con un aviso de menor prioridad.
        if (tiempoRestanteBanner > 0.2f && estilo.Prioridad < prioridadActualBanner)
        {
            return;
        }

        prioridadActualBanner = estilo.Prioridad;
        tiempoRestanteBanner = Mathf.Max(1f, duracion);
        BannerDuracion = tiempoRestanteBanner;
        BannerMensaje = mensaje;
        BannerTipo = tipo;

        if (panelBanner != null)
        {
            panelBanner.gameObject.SetActive(true);
            panelBanner.color = estilo.ColorFondo;
        }

        if (textoBanner != null)
        {
            textoBanner.text = estilo.FormatearMensaje(mensaje);
            textoBanner.color = estilo.ColorTexto;
        }
    }

    public void EstablecerPromptInteraccion(string texto)
    {
        PromptActual = texto;
        if (textoPromptInteraccion == null)
        {
            return;
        }

        bool mostrar = !string.IsNullOrEmpty(texto);
        if (textoPromptInteraccion.gameObject.activeSelf != mostrar)
        {
            textoPromptInteraccion.gameObject.SetActive(mostrar);
        }

        if (mostrar)
        {
            textoPromptInteraccion.text = texto;
        }
    }

    public void OcultarHUD()
    {
        if (canvasHUD != null)
        {
            canvasHUD.gameObject.SetActive(false);
        }
    }

    void ActualizarTemporizadorBanner()
    {
        if (tiempoRestanteBanner <= 0f)
        {
            return;
        }

        tiempoRestanteBanner -= Time.deltaTime;
        if (tiempoRestanteBanner <= 0f)
        {
            prioridadActualBanner = 0;
            if (panelBanner != null)
            {
                panelBanner.gameObject.SetActive(false);
            }
        }
    }

    void BuscarReferenciasJugador()
    {
        if (jugadorControlador == null)
        {
            jugadorControlador = FindAnyObjectByType<ControladorPrimeraPersona>();
        }
        if (jugadorControlador != null && jugadorExtintor == null)
        {
            jugadorExtintor = jugadorControlador.GetComponent<ControladorExtintor>();
        }
    }

    void ActualizarPanelJugador()
    {
        if (jugadorControlador == null)
        {
            BuscarReferenciasJugador();
        }
        if (jugadorControlador == null)
        {
            return;
        }

        if (jugadorExtintor == null)
        {
            jugadorExtintor = jugadorControlador.GetComponent<ControladorExtintor>();
        }

        SistemaEstamina estamina = jugadorControlador.Estamina;
        if (barraEstaminaUI != null && estamina != null)
        {
            barraEstaminaUI.maxValue = estamina.EstaminaMaxima;
            barraEstaminaUI.value = estamina.EstaminaActual;
        }

        if (textoEstadoJugador != null)
        {
            StringBuilder sb = new StringBuilder();
            string postura = jugadorControlador.EstaAgachado
                ? "Postura: AGACHADO (Menor daño por humo)"
                : (jugadorControlador.EstaCorriendo ? "Postura: CORRIENDO" : "Postura: DE PIE");
            sb.AppendLine(postura);

            if (estamina != null)
            {
                string estadoEst = estamina.EstaAgotado ? " [AGOTADO]" : "";
                sb.AppendLine($"Resistencia: {Mathf.RoundToInt(estamina.Porcentaje * 100f)}%{estadoEst}");
            }

            GestorHerramientasJugador gestorHerramientas = jugadorControlador.GetComponent<GestorHerramientasJugador>();
            if (gestorHerramientas != null && gestorHerramientas.HerramientasPoseidas.Count > 0)
            {
                for (int i = 0; i < gestorHerramientas.HerramientasPoseidas.Count; i++)
                {
                    HerramientaManoBase h = gestorHerramientas.HerramientasPoseidas[i];
                    if (h == null) continue;
                    string marca = h.EstaActivaEnMano ? "▶ " : "   ";
                    sb.AppendLine($"{marca}[{h.RanuraPreferida}] {h.ObtenerTextoEstadoHUD()}");
                }
            }
            else if (jugadorExtintor != null && jugadorExtintor.TieneExtintor)
            {
                sb.AppendLine(jugadorExtintor.ObtenerTextoEstadoHUD());
            }

            textoEstadoJugador.text = sb.ToString().TrimEnd();
        }
    }

    void ActualizarPanelMisiones()
    {
        if (textoMisionesYEstado == null)
        {
            return;
        }

        GestorSimulacro sim = GestorSimulacro.Instancia;
        if (sim == null)
        {
            textoMisionesYEstado.text = "SIMULACRO FICCT\nEsperando inicio de emergencia...";
            return;
        }

        StringBuilder sb = new StringBuilder();
        string fase = sim.EmergenciaActiva ? "EMERGENCIA EN CURSO" : "ACTIVIDAD NORMAL";
        sb.AppendLine($"<b>SIMULACRO FICCT — {fase}</b>");

        if (sim.EmergenciaActiva)
        {
            sb.AppendLine($"Tiempo evacuación: {sim.FormatearTiempo(sim.TiempoEvacuacion)}");
        }

        sb.AppendLine($"Personas evacuadas: {sim.PersonasEvacuadasTotal}/{sim.TotalPersonasRegistradas}");
        sb.AppendLine($"Personas rescatadas: {sim.PersonasEspecialesSalvadas}/{sim.MetaPersonasASalvar}");

        IReadOnlyList<MisionBase> misiones = sim.Misiones;
        if (misiones != null && misiones.Count > 0)
        {
            sb.AppendLine("\n<b>Misiones:</b>");
            for (int i = 0; i < misiones.Count; i++)
            {
                MisionBase m = misiones[i];
                if (m == null) continue;
                string icono = m.Estado == EstadoMision.Completada ? "[OK]" :
                               (m.Estado == EstadoMision.Fallida ? "[X]" : "[..]");
                sb.AppendLine($"{icono} {m.ObtenerResumenHUD()}");
            }
        }

        if (sim.EmergenciaActiva)
        {
            sb.AppendLine("\nObjetivo final: Llega al Punto de Encuentro (Patio).");
        }

        textoMisionesYEstado.text = sb.ToString().TrimEnd();
    }

    void AsegurarComponentesHUD()
    {
        if (fuenteBase == null)
        {
            fuenteBase = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (fuenteBase == null)
            {
                fuenteBase = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }
        }

        if (canvasHUD == null)
        {
            GameObject canvasObj = new GameObject("Canvas_HUD_Simulacro");
            canvasObj.transform.SetParent(transform, false);
            canvasHUD = canvasObj.AddComponent<Canvas>();
            canvasHUD.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasHUD.sortingOrder = 50;

            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = EscalaUI.ReferenciaCanvas;   // HUD 1.3× más grande
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            scaler.matchWidthOrHeight = 0.5f;

            canvasObj.AddComponent<GraphicRaycaster>();

            // Retícula central sutil
            Image reticula = CrearPanel("Reticula", canvasHUD.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(6f, 6f), new Color(1f, 1f, 1f, 0.7f));
            reticula.raycastTarget = false;
        }

        if (panelBanner == null)
        {
            panelBanner = CrearPanel("BannerIndicacion", canvasHUD.transform,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -65f), new Vector2(560f, 76f),
                new Color(0.08f, 0.14f, 0.22f, 0.88f));

            textoBanner = CrearTexto("TextoBanner", panelBanner.transform,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                23, TextAnchor.MiddleCenter, Color.white);
            // Mensajes largos: se achican un poco en lugar de salirse del cartel.
            textoBanner.resizeTextForBestFit = true;
            textoBanner.resizeTextMinSize = 15;
            textoBanner.resizeTextMaxSize = 23;
            textoBanner.verticalOverflow = VerticalWrapMode.Truncate;
            panelBanner.gameObject.SetActive(false);
        }

        if (textoPromptInteraccion == null)
        {
            Image fondoPrompt = CrearPanel("PanelPromptInteraccion", canvasHUD.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -58f), new Vector2(460f, 44f),
                new Color(0f, 0f, 0f, 0.65f));
            textoPromptInteraccion = CrearTexto("TextoPrompt", fondoPrompt.transform,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                22, TextAnchor.MiddleCenter, new Color(1f, 0.95f, 0.6f, 1f));
            // Movemos la referencia al texto pero controlamos visibilidad en el texto; mejor si desactivamos solo el texto o contenedor:
            fondoPrompt.raycastTarget = false;
            // Hacemos que el texto lleve un Outline limpio y usamos el texto directamente sobre un contenedor transparente:
            Destroy(fondoPrompt.GetComponent<Image>());
            Outline borde = textoPromptInteraccion.gameObject.AddComponent<Outline>();
            borde.effectColor = new Color(0f, 0f, 0f, 0.9f);
            borde.effectDistance = new Vector2(1.5f, -1.5f);
            textoPromptInteraccion.gameObject.SetActive(false);
        }

        if (textoMisionesYEstado == null)
        {
            Image panelMisiones = CrearPanel("PanelMisiones", canvasHUD.transform,
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-230f, -185f), new Vector2(420f, 320f),
                new Color(0.05f, 0.08f, 0.12f, 0.74f));

            textoMisionesYEstado = CrearTexto("TextoMisiones", panelMisiones.transform,
                Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-24f, -20f),
                18, TextAnchor.UpperLeft, new Color(0.93f, 0.96f, 1f, 1f));
            textoMisionesYEstado.supportRichText = true;
        }

        if (textoEstadoJugador == null)
        {
            Image panelEstado = CrearPanel("PanelEstadoJugador", canvasHUD.transform,
                new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(245f, 105f), new Vector2(455f, 155f),
                new Color(0.05f, 0.08f, 0.12f, 0.72f));

            textoEstadoJugador = CrearTexto("TextoEstadoJugador", panelEstado.transform,
                new Vector2(0f, 0.25f), Vector2.one, new Vector2(0f, 6f), new Vector2(-24f, -16f),
                18, TextAnchor.UpperLeft, Color.white);

            barraEstaminaUI = CrearBarraSimple("BarraEstamina", panelEstado.transform,
                new Vector2(0.5f, 0f), new Vector2(0f, 22f), new Vector2(376f, 14f),
                new Color(0.2f, 0.75f, 0.95f, 1f));
        }
    }

    Image CrearPanel(string nombre, Transform padre, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 posAnclada, Vector2 tamano, Color color)
    {
        GameObject obj = new GameObject(nombre);
        obj.transform.SetParent(padre, false);
        RectTransform rt = obj.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = posAnclada;
        rt.sizeDelta = tamano;

        Image img = obj.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    Text CrearTexto(string nombre, Transform padre, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 posAnclada, Vector2 deltaTamano, int tamFuente, TextAnchor alineacion, Color color)
    {
        GameObject obj = new GameObject(nombre);
        obj.transform.SetParent(padre, false);
        RectTransform rt = obj.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.anchoredPosition = posAnclada;
        rt.sizeDelta = deltaTamano;

        Text txt = obj.AddComponent<Text>();
        txt.font = fuenteBase;
        txt.fontSize = tamFuente;
        txt.alignment = alineacion;
        txt.color = color;
        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        txt.raycastTarget = false;
        return txt;
    }

    Slider CrearBarraSimple(string nombre, Transform padre, Vector2 anchor, Vector2 pos, Vector2 tamano, Color colorRelleno)
    {
        Image fondo = CrearPanel(nombre, padre, anchor, anchor, pos, tamano, new Color(0.15f, 0.18f, 0.22f, 0.9f));
        Slider slider = fondo.gameObject.AddComponent<Slider>();
        slider.interactable = false;

        GameObject areaRelleno = new GameObject("FillArea");
        areaRelleno.transform.SetParent(fondo.transform, false);
        RectTransform rtArea = areaRelleno.AddComponent<RectTransform>();
        rtArea.anchorMin = Vector2.zero;
        rtArea.anchorMax = Vector2.one;
        rtArea.sizeDelta = new Vector2(-4f, -4f);

        Image relleno = CrearPanel("Fill", areaRelleno.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, colorRelleno);
        slider.fillRect = relleno.rectTransform;
        slider.minValue = 0f;
        slider.maxValue = 100f;
        slider.value = 100f;
        return slider;
    }
}
