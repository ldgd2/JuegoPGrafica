using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Kit de dibujo del HUD: paneles redondeados, barras, "teclas" y texto con teclas incrustadas.
/// Todo en coordenadas de <see cref="EscalaUI"/> (llamar EscalaUI.Aplicar() antes).
/// </summary>
public static class EstiloHUD
{
    public static readonly Color Fondo = new Color(0.04f, 0.05f, 0.07f, 0.78f);
    public static readonly Color FondoSuave = new Color(0.04f, 0.05f, 0.07f, 0.55f);
    public static readonly Color Acento = new Color(1f, 0.72f, 0.25f);
    public static readonly Color Vida = new Color(0.86f, 0.22f, 0.2f);
    public static readonly Color Resistencia = new Color(0.3f, 0.72f, 0.95f);
    public static readonly Color Bien = new Color(0.35f, 0.85f, 0.45f);
    public static readonly Color Texto = new Color(0.94f, 0.94f, 0.92f);
    public static readonly Color TextoTenue = new Color(0.68f, 0.7f, 0.72f);

    static Texture2D redondeada;
    static GUIStyle estPanel;
    static readonly Dictionary<int, GUIStyle> estilos = new Dictionary<int, GUIStyle>();

    /// <summary>True cuando el HUD no debe verse (intro, muerte en cámara lenta, cámara de muertes, fin).</summary>
    public static bool Oculto
    {
        get
        {
            if (CamaraMuertes.Activa || DirectorHistoriaFICCT.EnIntro) return true;
            if (GestorSimulacro.Instancia != null && GestorSimulacro.Instancia.SimulacroFinalizado) return true;
            return SistemaRelevoJugador.SecuenciaActiva;
        }
    }

    static void Preparar()
    {
        if (redondeada != null) return;
        const int t = 32;
        const float radio = 9f;
        redondeada = new Texture2D(t, t, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        for (int y = 0; y < t; y++)
            for (int x = 0; x < t; x++)
            {
                float dx = Mathf.Max(0f, Mathf.Max(radio - x - 0.5f, x + 0.5f - (t - radio)));
                float dy = Mathf.Max(0f, Mathf.Max(radio - y - 0.5f, y + 0.5f - (t - radio)));
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                redondeada.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(radio - d + 0.5f)));
            }
        redondeada.Apply();
        estPanel = new GUIStyle { normal = { background = redondeada }, border = new RectOffset(10, 10, 10, 10) };
    }

    public static void Panel(Rect r, Color c)
    {
        Preparar();
        if (Event.current.type != EventType.Repaint) return;
        Color antes = GUI.color;
        GUI.color = c;
        estPanel.Draw(r, false, false, false, false);
        GUI.color = antes;
    }

    public static void Barra(Rect r, float valor, Color relleno, Color? fondo = null)
    {
        Panel(r, fondo ?? new Color(1f, 1f, 1f, 0.12f));
        valor = Mathf.Clamp01(valor);
        if (valor > 0.001f)
        {
            Panel(new Rect(r.x, r.y, Mathf.Max(r.height, r.width * valor), r.height), relleno);
        }
    }

    public static GUIStyle Estilo(int tam, FontStyle f = FontStyle.Normal, TextAnchor a = TextAnchor.MiddleLeft)
    {
        int clave = tam * 100 + (int)f * 10 + (int)a;
        if (!estilos.TryGetValue(clave, out GUIStyle s) || s == null)
        {
            s = new GUIStyle(GUI.skin.label) { fontSize = tam, fontStyle = f, alignment = a, richText = true, wordWrap = false, clipping = TextClipping.Overflow };
            s.normal.textColor = Color.white;
            s.padding = new RectOffset(0, 0, 0, 0);
            s.margin = new RectOffset(0, 0, 0, 0);
            estilos[clave] = s;
        }
        return s;
    }

    public static void Etiqueta(Rect r, string texto, GUIStyle s, Color c, bool sombra = true)
    {
        Color antes = GUI.color;
        if (sombra)
        {
            GUI.color = new Color(0, 0, 0, 0.7f * c.a);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), Regex.Replace(texto, "<color=[^>]+>|</color>", ""), s);
        }
        GUI.color = c;
        GUI.Label(r, texto, s);
        GUI.color = antes;
    }

    /// <summary>Dibuja una tecla (ej. "E", "Clic Der.") y devuelve su ancho.</summary>
    public static float Tecla(float x, float yCentro, string tecla, int tam = 14)
    {
        GUIStyle s = Estilo(tam, FontStyle.Bold, TextAnchor.MiddleCenter);
        float w = Mathf.Max(tam * 1.7f, s.CalcSize(new GUIContent(tecla)).x + tam * 0.9f);
        float h = tam * 1.65f;
        Rect r = new Rect(x, yCentro - h * 0.5f, w, h);
        Panel(new Rect(r.x, r.y + 2f, r.width, r.height), new Color(0f, 0f, 0f, 0.55f));
        Panel(r, new Color(0.93f, 0.93f, 0.9f, 0.96f));
        Color antes = GUI.color;
        GUI.color = new Color(0.08f, 0.08f, 0.1f);
        GUI.Label(r, tecla, s);
        GUI.color = antes;
        return w;
    }

    static readonly Regex tokens = new Regex(@"\[([^\]]+)\]");

    /// <summary>Mide un texto con teclas incrustadas "[E] Abrir puerta".</summary>
    public static float MedirConTeclas(string texto, int tam)
    {
        float w = 0f;
        GUIStyle s = Estilo(tam);
        GUIStyle sk = Estilo(tam, FontStyle.Bold, TextAnchor.MiddleCenter);
        int i = 0;
        foreach (Match m in tokens.Matches(texto))
        {
            if (m.Index > i) w += s.CalcSize(new GUIContent(texto.Substring(i, m.Index - i))).x;
            w += Mathf.Max(tam * 1.7f, sk.CalcSize(new GUIContent(m.Groups[1].Value)).x + tam * 0.9f) + 6f;
            i = m.Index + m.Length;
        }
        if (i < texto.Length) w += s.CalcSize(new GUIContent(texto.Substring(i))).x;
        return w;
    }

    /// <summary>Texto con las [teclas] dibujadas como teclas. Devuelve el ancho usado.</summary>
    public static float TextoConTeclas(float x, float yCentro, string texto, int tam, Color c)
    {
        GUIStyle s = Estilo(tam);
        float x0 = x;
        int i = 0;
        foreach (Match m in tokens.Matches(texto))
        {
            if (m.Index > i) x += Segmento(x, yCentro, texto.Substring(i, m.Index - i), s, c, tam);
            x += 3f;
            x += Tecla(x, yCentro, m.Groups[1].Value, tam - 1) + 3f;
            i = m.Index + m.Length;
        }
        if (i < texto.Length) x += Segmento(x, yCentro, texto.Substring(i), s, c, tam);
        return x - x0;
    }

    static float Segmento(float x, float yCentro, string t, GUIStyle s, Color c, int tam)
    {
        float w = s.CalcSize(new GUIContent(t)).x;
        Etiqueta(new Rect(x, yCentro - tam, w + 4f, tam * 2f), t, s, c);
        return w;
    }

    public static void Punto(Vector2 centro, float radio, Color c)
    {
        Panel(new Rect(centro.x - radio, centro.y - radio, radio * 2f, radio * 2f), c);
    }
}

/// <summary>
/// HUD del jugador: vida/resistencia y estado (abajo izquierda), inventario con teclas (abajo centro),
/// mira con acciones disponibles (centro), avisos (arriba centro), situación de la evacuación (arriba derecha)
/// y la ayuda de controles con [F1].
/// </summary>
public class HUDSupervivencia : MonoBehaviour
{
    ControladorPrimeraPersona fp;
    SaludJugador salud;
    InventarioPersona inventario;
    IdentidadPersona identidad;
    ManipuladorObjetosFisicos manipulador;
    ComandanteNPC comandante;
    bool ayudaVisible;
    float ayudaInicialHasta;
    float vidaMostrada = 1f;
    float golpeHasta;

    void Awake()
    {
        GestorIndicaciones.HUDExterno = true;
        fp = GetComponent<ControladorPrimeraPersona>();
        salud = GetComponent<SaludJugador>();
        inventario = GetComponent<InventarioPersona>();
        identidad = GetComponent<IdentidadPersona>();
        manipulador = GetComponent<ManipuladorObjetosFisicos>();
        ayudaInicialHasta = Time.time + 30f;
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame) ayudaVisible = !ayudaVisible;
        if (inventario == null) inventario = GetComponent<InventarioPersona>();
        if (identidad == null) identidad = GetComponent<IdentidadPersona>();
        if (manipulador == null) manipulador = GetComponent<ManipuladorObjetosFisicos>();
        if (salud != null)
        {
            float p = salud.PorcentajeVida;
            if (p < vidaMostrada - 0.02f) golpeHasta = Time.time + 0.5f;
            vidaMostrada = Mathf.MoveTowards(vidaMostrada, p, Time.deltaTime * 0.6f);
            if (p > vidaMostrada) vidaMostrada = p;
        }
    }

    void OnGUI()
    {
        if (EstiloHUD.Oculto) return;
        EscalaUI.Aplicar();
        GUI.depth = 10;
        float W = EscalaUI.Ancho, H = EscalaUI.Alto;

        DibujarMira(W, H);
        DibujarAviso(W);
        DibujarSituacion(W);
        DibujarVitales(H);
        DibujarInventario(W, H);
        DibujarAyuda(W, H);
    }

    // ─────────────────────────────── Centro ───────────────────────────────

    void DibujarMira(float W, float H)
    {
        Vector2 c = new Vector2(W * 0.5f, H * 0.5f);
        string prompt = GestorIndicaciones.Instancia != null ? GestorIndicaciones.Instancia.PromptActual : null;
        string ayuda = manipulador != null ? manipulador.TextoAyuda : null;
        if (comandante == null) comandante = GetComponent<ComandanteNPC>();
        string orden = comandante != null ? comandante.Pista : null;
        bool hayAccion = !string.IsNullOrEmpty(prompt) || !string.IsNullOrEmpty(ayuda);

        if (hayAccion)
        {
            EstiloHUD.Punto(c, 9f, new Color(1f, 1f, 1f, 0.22f));
            EstiloHUD.Punto(c, 3.5f, EstiloHUD.Acento);
        }
        else
        {
            EstiloHUD.Punto(c, 2.5f, new Color(1f, 1f, 1f, 0.75f));
        }

        float y = c.y + 46f;
        if (!string.IsNullOrEmpty(prompt)) { Accion(W, y, prompt); y += 36f; }
        if (!string.IsNullOrEmpty(ayuda)) { Accion(W, y, ayuda); y += 36f; }
        if (!string.IsNullOrEmpty(orden)) Accion(W, y, orden);
    }

    static void Accion(float W, float y, string texto)
    {
        const int tam = 16;
        float w = EstiloHUD.MedirConTeclas(texto, tam) + 28f;
        Rect r = new Rect(W * 0.5f - w * 0.5f, y - 15f, w, 30f);
        EstiloHUD.Panel(r, EstiloHUD.FondoSuave);
        EstiloHUD.TextoConTeclas(r.x + 14f, y, texto, tam, EstiloHUD.Texto);
    }

    // ─────────────────────────────── Avisos ───────────────────────────────

    void DibujarAviso(float W)
    {
        GestorIndicaciones g = GestorIndicaciones.Instancia;
        if (g == null || g.BannerRestante <= 0f || string.IsNullOrEmpty(g.BannerMensaje)) return;

        Color acento; string etiqueta;
        switch (g.BannerTipo)
        {
            case TipoIndicacion.MisionCumplida: acento = EstiloHUD.Bien; etiqueta = "BIEN"; break;
            case TipoIndicacion.Advertencia: acento = EstiloHUD.Acento; etiqueta = "ALERTA"; break;
            case TipoIndicacion.PeligroCritico: acento = new Color(1f, 0.3f, 0.25f); etiqueta = "PELIGRO"; break;
            case TipoIndicacion.InstruccionControl: acento = EstiloHUD.Resistencia; etiqueta = "GUÍA"; break;
            default: acento = new Color(0.75f, 0.8f, 0.9f); etiqueta = "AVISO"; break;
        }
        float entrada = Mathf.Clamp01((g.BannerDuracion - g.BannerRestante) / 0.25f);
        float salida = Mathf.Clamp01(g.BannerRestante / 0.4f);
        float a = Mathf.Min(entrada, salida);

        const int tam = 17;
        GUIStyle s = EstiloHUD.Estilo(tam, FontStyle.Normal, TextAnchor.MiddleLeft);
        s.wordWrap = true;
        float ancho = Mathf.Min(640f, W - 520f);
        float alto = Mathf.Max(44f, s.CalcHeight(new GUIContent(g.BannerMensaje), ancho - 118f) + 18f);
        Rect r = new Rect(W * 0.5f - ancho * 0.5f, 14f - (1f - entrada) * 20f, ancho, alto);
        Color antes = GUI.color;
        GUI.color = new Color(1, 1, 1, a);
        EstiloHUD.Panel(r, EstiloHUD.Fondo);
        EstiloHUD.Panel(new Rect(r.x, r.y, 6f, r.height), acento);
        GUIStyle se = EstiloHUD.Estilo(12, FontStyle.Bold, TextAnchor.MiddleLeft);
        EstiloHUD.Etiqueta(new Rect(r.x + 16f, r.y, 80f, r.height), etiqueta, se, new Color(acento.r, acento.g, acento.b, a));
        EstiloHUD.Etiqueta(new Rect(r.x + 92f, r.y + 2f, ancho - 108f, r.height - 4f), g.BannerMensaje, s, new Color(1, 1, 1, a));
        s.wordWrap = false;
        GUI.color = antes;
    }

    // ─────────────────────────────── Situación ───────────────────────────────

    void DibujarSituacion(float W)
    {
        GestorSimulacro sim = GestorSimulacro.Instancia;
        if (sim == null || !sim.EmergenciaActiva) return;

        IReadOnlyList<MisionBase> misiones = sim.Misiones;
        int lineas = 2 + (misiones != null ? misiones.Count : 0);
        float ancho = 300f, alto = 40f + lineas * 22f;
        Rect r = new Rect(W - ancho - 14f, 14f, ancho, alto);
        EstiloHUD.Panel(r, EstiloHUD.Fondo);
        GUIStyle t = EstiloHUD.Estilo(13, FontStyle.Bold);
        GUIStyle s = EstiloHUD.Estilo(14);
        EstiloHUD.Etiqueta(new Rect(r.x + 14f, r.y + 8f, ancho, 20f), "EVACUACIÓN", t, EstiloHUD.Acento);
        EstiloHUD.Etiqueta(new Rect(r.x + 110f, r.y + 8f, ancho - 124f, 20f), sim.FormatearTiempo(sim.TiempoEvacuacion), EstiloHUD.Estilo(13, FontStyle.Bold, TextAnchor.MiddleRight), EstiloHUD.TextoTenue);

        float y = r.y + 34f;
        Fila(r.x, ref y, $"En el patio: <b>{sim.PersonasEvacuadasTotal}/{sim.TotalPersonasRegistradas}</b>", 0, s);
        Fila(r.x, ref y, $"Rescatados: <b>{sim.PersonasEspecialesSalvadas}/{sim.MetaPersonasASalvar}</b>",
            sim.PersonasEspecialesSalvadas >= sim.MetaPersonasASalvar ? 1 : 0, s);
        if (misiones != null)
        {
            foreach (MisionBase m in misiones)
            {
                if (m == null) continue;
                int estado = m.Estado == EstadoMision.Completada ? 1 : m.Estado == EstadoMision.Fallida ? -1 : 0;
                Fila(r.x, ref y, $"{m.Titulo} <color=#9aa0a6>({m.ObtenerProgresoTexto()})</color>", estado, s);
            }
        }
    }

    static void Fila(float x, ref float y, string texto, int estado, GUIStyle s)
    {
        Color c = estado > 0 ? EstiloHUD.Bien : estado < 0 ? new Color(0.9f, 0.3f, 0.3f) : new Color(1f, 1f, 1f, 0.35f);
        EstiloHUD.Punto(new Vector2(x + 20f, y + 10f), estado == 0 ? 3.5f : 5f, c);
        EstiloHUD.Etiqueta(new Rect(x + 32f, y, 260f, 20f), texto, s, estado > 0 ? new Color(0.75f, 0.95f, 0.78f) : EstiloHUD.Texto);
        y += 22f;
    }

    // ─────────────────────────────── Vitales ───────────────────────────────

    void DibujarVitales(float H)
    {
        if (salud == null) return;
        float ancho = 330f;
        List<(string, Color)> estados = Estados();
        float alto = 92f + (estados.Count > 0 ? 28f : 0f);
        Rect r = new Rect(14f, H - alto - 14f, ancho, alto);
        EstiloHUD.Panel(r, EstiloHUD.Fondo);

        string nombre = identidad != null ? identidad.Nombre : "Tú";
        string detalle = identidad != null ? $"{identidad.Edad} años · {identidad.Estatura:0.00} m" : "";
        EstiloHUD.Etiqueta(new Rect(r.x + 14f, r.y + 8f, ancho - 28f, 22f), $"<b>{nombre}</b>", EstiloHUD.Estilo(16), EstiloHUD.Texto);
        EstiloHUD.Etiqueta(new Rect(r.x + 14f, r.y + 8f, ancho - 28f, 22f), detalle, EstiloHUD.Estilo(12, FontStyle.Normal, TextAnchor.MiddleRight), EstiloHUD.TextoTenue);

        // Vida (con "golpe" que se vacía despacio)
        float p = salud.PorcentajeVida;
        Rect bv = new Rect(r.x + 14f, r.y + 38f, ancho - 80f, 14f);
        EstiloHUD.Barra(bv, vidaMostrada, new Color(1f, 0.85f, 0.75f, 0.5f));
        Color cv = p < 0.3f ? Color.Lerp(EstiloHUD.Vida, Color.white, Mathf.PingPong(Time.time * 2f, 0.5f)) : EstiloHUD.Vida;
        EstiloHUD.Panel(new Rect(bv.x, bv.y, Mathf.Max(bv.height, bv.width * p), bv.height), cv);
        EstiloHUD.Etiqueta(new Rect(bv.xMax + 8f, bv.y - 4f, 60f, 22f), $"<b>{Mathf.CeilToInt(salud.VidaActual)}</b>", EstiloHUD.Estilo(16), Time.time < golpeHasta ? new Color(1f, 0.5f, 0.45f) : EstiloHUD.Texto);
        EstiloHUD.Etiqueta(new Rect(r.x + 14f, bv.yMax + 1f, 100f, 14f), "VIDA", EstiloHUD.Estilo(10, FontStyle.Bold), EstiloHUD.TextoTenue, false);

        // Resistencia
        SistemaEstamina e = fp != null ? fp.Estamina : null;
        if (e != null)
        {
            Rect be = new Rect(r.x + 14f, r.y + 68f, ancho - 80f, 8f);
            EstiloHUD.Barra(be, e.Porcentaje, e.EstaAgotado ? new Color(0.5f, 0.55f, 0.6f) : EstiloHUD.Resistencia);
            EstiloHUD.Etiqueta(new Rect(be.xMax + 8f, be.y - 6f, 70f, 20f), "RESIST.", EstiloHUD.Estilo(10, FontStyle.Bold), EstiloHUD.TextoTenue, false);
        }

        // Estados
        float x = r.x + 14f;
        foreach ((string texto, Color c) in estados)
        {
            GUIStyle s = EstiloHUD.Estilo(12, FontStyle.Bold, TextAnchor.MiddleCenter);
            float w = s.CalcSize(new GUIContent(texto)).x + 16f;
            Rect chip = new Rect(x, r.yMax - 32f, w, 22f);
            EstiloHUD.Panel(chip, new Color(c.r, c.g, c.b, 0.28f));
            EstiloHUD.Etiqueta(chip, texto, s, c, false);
            x += w + 6f;
        }
    }

    List<(string, Color)> Estados()
    {
        List<(string, Color)> l = new List<(string, Color)>();
        if (salud != null && salud.EstaEnHumo)
        {
            bool agachado = fp != null && fp.EstaAgachado;
            l.Add(agachado ? ("HUMO · agachado", EstiloHUD.Acento) : ("HUMO · ¡AGÁCHATE! (C)", new Color(1f, 0.4f, 0.35f)));
        }
        else if (fp != null && fp.EstaAgachado) l.Add(("AGACHADO", EstiloHUD.TextoTenue));
        if (salud != null && salud.EstaArdiendo) l.Add(("¡EN LLAMAS!", new Color(1f, 0.45f, 0.2f)));
        if (fp != null && fp.Estamina != null && fp.Estamina.EstaAgotado) l.Add(("AGOTADO", new Color(0.6f, 0.75f, 0.9f)));
        if (manipulador != null && manipulador.SosteniendoObjeto)
            l.Add((manipulador.ModoActual == ManipuladorObjetosFisicos.Modo.Arrastrar ? "ARRASTRANDO" : "CARGANDO", EstiloHUD.Acento));
        if (salud != null && salud.PorcentajeVida < 0.3f) l.Add(("HERIDO GRAVE", new Color(1f, 0.4f, 0.35f)));
        return l;
    }

    // ─────────────────────────────── Inventario ───────────────────────────────

    void DibujarInventario(float W, float H)
    {
        ControladorExtintor ext = GetComponent<ControladorExtintor>();
        HerramientaContundente tubo = GetComponent<HerramientaContundente>();
        bool tieneExt = ext != null && ext.TieneExtintor;
        bool tieneTubo = tubo != null && tubo.EstaPoseida;
        int botiquines = inventario != null ? inventario.Botiquines : 0;
        int comida = inventario != null ? inventario.Comida : 0;

        const float lado = 74f, sep = 8f;
        int n = 4;
        float total = n * lado + (n - 1) * sep;
        float x = W * 0.5f - total * 0.5f;
        float y = H - lado - 16f;

        Ranura(new Rect(x, y, lado, lado), "1", "Extintor", tieneExt, tieneExt && ext.EstaActivaEnMano,
            tieneExt ? $"{Mathf.RoundToInt(ext.PorcentajeCarga * 100f)}%" : "", tieneExt ? ext.PorcentajeCarga : -1f);
        Ranura(new Rect(x + (lado + sep), y, lado, lado), "2", "Barra", tieneTubo, tieneTubo && tubo.EstaActivaEnMano, "", -1f);
        Ranura(new Rect(x + 2 * (lado + sep), y, lado, lado), "3", "Botiquín", botiquines > 0, false, botiquines > 0 ? $"x{botiquines}" : "", -1f);
        Ranura(new Rect(x + 3 * (lado + sep), y, lado, lado), "4", "Comida", comida > 0, false, comida > 0 ? $"x{comida}" : "", -1f);

        // Capacidad (bolsillos o mochila)
        if (inventario != null)
        {
            string cap = $"{(inventario.TieneMochila ? "MOCHILA" : "BOLSILLOS")}  {inventario.Ocupado}/{inventario.Capacidad}";
            GUIStyle s = EstiloHUD.Estilo(12, FontStyle.Bold, TextAnchor.MiddleCenter);
            float w = s.CalcSize(new GUIContent(cap)).x + 22f;
            Rect r = new Rect(W * 0.5f - w * 0.5f, y - 28f, w, 22f);
            EstiloHUD.Panel(r, EstiloHUD.FondoSuave);
            EstiloHUD.Etiqueta(r, cap, s, inventario.Libre == 0 ? EstiloHUD.Acento : EstiloHUD.TextoTenue, false);
        }

        bool algunaEnMano = (tieneExt && ext.EstaActivaEnMano) || (tieneTubo && tubo.EstaActivaEnMano);
        if (algunaEnMano)
        {
            EstiloHUD.TextoConTeclas(x + total + 14f, y + lado * 0.5f - 12f, "[Clic Izq.] Usar", 13, EstiloHUD.TextoTenue);
            EstiloHUD.TextoConTeclas(x + total + 14f, y + lado * 0.5f + 14f, "[Q] Guardar", 13, EstiloHUD.TextoTenue);
        }
    }

    static void Ranura(Rect r, string tecla, string nombre, bool tiene, bool activa, string valor, float carga)
    {
        EstiloHUD.Panel(r, activa ? new Color(EstiloHUD.Acento.r, EstiloHUD.Acento.g, EstiloHUD.Acento.b, 0.9f) : EstiloHUD.Fondo);
        if (activa) EstiloHUD.Panel(new Rect(r.x + 3f, r.y + 3f, r.width - 6f, r.height - 6f), EstiloHUD.Fondo);
        float a = tiene ? 1f : 0.35f;
        EstiloHUD.Tecla(r.x + 6f, r.y + 14f, tecla, 11);
        EstiloHUD.Etiqueta(new Rect(r.x, r.y + 26f, r.width, 22f), nombre, EstiloHUD.Estilo(13, FontStyle.Bold, TextAnchor.MiddleCenter),
            new Color(1f, 1f, 1f, a));
        if (!string.IsNullOrEmpty(valor))
        {
            EstiloHUD.Etiqueta(new Rect(r.x, r.y + 46f, r.width, 18f), valor, EstiloHUD.Estilo(13, FontStyle.Normal, TextAnchor.MiddleCenter), EstiloHUD.Acento);
        }
        if (carga >= 0f)
        {
            EstiloHUD.Barra(new Rect(r.x + 8f, r.yMax - 8f, r.width - 16f, 4f), carga, EstiloHUD.Resistencia);
        }
    }

    // ─────────────────────────────── Ayuda ───────────────────────────────

    void DibujarAyuda(float W, float H)
    {
        if (!ayudaVisible)
        {
            string pista = Time.time < ayudaInicialHasta ? "[F1] Ver controles" : "[F1] Controles";
            float w = EstiloHUD.MedirConTeclas(pista, 13) + 20f;
            Rect rp = new Rect(W - w - 14f, H - 40f, w, 28f);
            EstiloHUD.Panel(rp, EstiloHUD.FondoSuave);
            EstiloHUD.TextoConTeclas(rp.x + 10f, rp.center.y, pista, 13, EstiloHUD.TextoTenue);
            return;
        }

        string[][] grupos =
        {
            new[] { "MOVERSE", "[W][A][S][D] Caminar", "[Shift] Correr", "[C] Agacharse (respiras menos humo)", "[Espacio] Saltar" },
            new[] { "INTERACTUAR", "[E] Usar / auxiliar / revisar cuerpos", "[F] Alzar o arrastrar objetos", "[Clic Der.] Lanzar lo que llevas" },
            new[] { "INVENTARIO", "[1] Extintor   [2] Barra", "[Clic Izq.] Usar herramienta  [Q] Guardar", "[3] / [H] Botiquín   [4] / [J] Comer" },
            new[] { "PERSONAS", "[G] Sumar / soltar del grupo", "[Z] Síganme / esperen   [B] Evacuen", "[V] Orden rápida  (mantener: ruleta)" },
        };
        float ancho = 760f, alto = 300f;
        Rect r = new Rect(W * 0.5f - ancho * 0.5f, H * 0.5f - alto * 0.5f, ancho, alto);
        EstiloHUD.Panel(r, new Color(0.03f, 0.04f, 0.05f, 0.92f));
        EstiloHUD.Etiqueta(new Rect(r.x + 24f, r.y + 14f, 400f, 26f), "<b>CONTROLES</b>", EstiloHUD.Estilo(20), EstiloHUD.Acento);
        EstiloHUD.TextoConTeclas(r.xMax - 140f, r.y + 27f, "[F1] Cerrar", 13, EstiloHUD.TextoTenue);
        for (int g = 0; g < grupos.Length; g++)
        {
            float gx = r.x + 24f + (g % 2) * (ancho * 0.5f);
            float gy = r.y + 56f + (g / 2) * 120f;
            EstiloHUD.Etiqueta(new Rect(gx, gy, 300f, 20f), grupos[g][0], EstiloHUD.Estilo(12, FontStyle.Bold), EstiloHUD.TextoTenue);
            for (int i = 1; i < grupos[g].Length; i++)
            {
                EstiloHUD.TextoConTeclas(gx, gy + 12f + i * 24f, grupos[g][i], 14, EstiloHUD.Texto);
            }
        }
    }
}
