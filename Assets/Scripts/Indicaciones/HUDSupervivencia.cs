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

    // ─────────────── Fondos degradados (negro → transparente) para que el texto se lea sobre cualquier cosa ───────────────

    public enum Desde { Izquierda, Derecha, Abajo, Arriba, Centro }
    static readonly Dictionary<Desde, Texture2D> degradados = new Dictionary<Desde, Texture2D>();

    static Texture2D Degradado(Desde d)
    {
        if (degradados.TryGetValue(d, out Texture2D t) && t != null) return t;
        const int n = 128;
        bool horizontal = d == Desde.Izquierda || d == Desde.Derecha || d == Desde.Centro;
        t = new Texture2D(horizontal ? n : 1, horizontal ? 1 : n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        for (int i = 0; i < n; i++)
        {
            float u = i / (n - 1f);
            float a;
            switch (d)
            {
                case Desde.Izquierda: a = 1f - u; break;
                case Desde.Derecha: a = u; break;
                case Desde.Abajo: a = 1f - u; break;      // en GUI la fila 0 de la textura queda abajo
                case Desde.Arriba: a = u; break;
                default: a = 1f - Mathf.Abs(u * 2f - 1f); a = Mathf.Clamp01(a * 2.2f); break;
            }
            a = Mathf.SmoothStep(0f, 1f, a);
            if (horizontal) t.SetPixel(i, 0, new Color(0f, 0f, 0f, a)); else t.SetPixel(0, i, new Color(0f, 0f, 0f, a));
        }
        t.Apply();
        degradados[d] = t;
        return t;
    }

    /// <summary>Fondo negro que se desvanece hacia un lado (opacidad máxima <paramref name="alfa"/>).</summary>
    public static void Degradar(Rect r, Desde d, float alfa)
    {
        if (Event.current.type != EventType.Repaint) return;
        Color antes = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, alfa);
        GUI.DrawTexture(r, Degradado(d), ScaleMode.StretchToFill, true);
        GUI.color = antes;
    }
}

/// <summary>
/// HUD mínimo: un punto de mira, la acción que puedes hacer, dos líneas finas de vida y aliento, y lo que llevas.
/// [TAB] abre y cierra el objetivo, las misiones, tu grupo y los controles.
/// </summary>
public class HUDSupervivencia : MonoBehaviour
{
    public static bool PanelAbierto { get; private set; }

    ControladorPrimeraPersona fp;
    SaludJugador salud;
    InventarioPersona inventario;
    ManipuladorObjetosFisicos manipulador;
    ComandanteNPC comandante;
    LinternaJugador linterna;
    float vidaMostrada = 1f;
    float alfaVitales = 1f;
    float ultimoCambio;

    void Awake()
    {
        GestorIndicaciones.HUDExterno = true;
        GestorIndicaciones.Silencio = true;   // sin carteles de avisos
        fp = GetComponent<ControladorPrimeraPersona>();
        salud = GetComponent<SaludJugador>();
        inventario = GetComponent<InventarioPersona>();
        manipulador = GetComponent<ManipuladorObjetosFisicos>();
    }

    void Update()
    {
        Keyboard k = Keyboard.current;
        if (k != null && k.tabKey.wasPressedThisFrame) PanelAbierto = !PanelAbierto;
        if (inventario == null) inventario = GetComponent<InventarioPersona>();
        if (manipulador == null) manipulador = GetComponent<ManipuladorObjetosFisicos>();
        if (linterna == null) linterna = GetComponent<LinternaJugador>();
        if (comandante == null) comandante = GetComponent<ComandanteNPC>();
        if (salud != null)
        {
            float p = salud.PorcentajeVida;
            if (Mathf.Abs(p - vidaMostrada) > 0.005f) ultimoCambio = Time.time;
            vidaMostrada = Mathf.MoveTowards(vidaMostrada, p, Time.deltaTime * 0.6f);
            if (p > vidaMostrada) vidaMostrada = p;
        }
        // Las barras se desvanecen cuando todo está bien
        SistemaEstamina e = fp != null ? fp.Estamina : null;
        bool importa = PanelAbierto || (salud != null && salud.PorcentajeVida < 0.99f) || (e != null && e.Porcentaje < 0.99f) || Time.time - ultimoCambio < 3f;
        alfaVitales = Mathf.MoveTowards(alfaVitales, importa ? 1f : 0.6f, Time.deltaTime * 1.5f);
    }

    void OnGUI()
    {
        if (EstiloHUD.Oculto) return;
        EscalaUI.Aplicar();
        GUI.depth = 10;
        float W = EscalaUI.Ancho, H = EscalaUI.Alto;

        DibujarMira(W, H);
        DibujarVitales(H);
        DibujarEquipo(W, H);
        DibujarCronometroEvacuacion(W);
        if (PanelAbierto) DibujarPanel(W, H);
    }

    // ─────────────────────────────── Texto simple ───────────────────────────────

    const string Ambar = "#ffc35a";
    static readonly Color Blanco = new Color(1f, 1f, 1f, 1f);
    static readonly Color Gris = new Color(0.78f, 0.79f, 0.8f, 1f);

    /// <summary>"[E] Abrir puerta" → la tecla en ámbar y el resto en blanco, sin cajas.</summary>
    static string Teclas(string t) =>
        System.Text.RegularExpressions.Regex.Replace(t ?? "", @"\[([^\]]+)\]", "<b><color=" + Ambar + ">$1</color></b>");

    static void Texto(Rect r, string texto, int tam, TextAnchor a, Color c, FontStyle f = FontStyle.Normal)
    {
        GUIStyle s = EstiloHUD.Estilo(tam, f, a);
        s.richText = true;
        EstiloHUD.Etiqueta(r, texto, s, c);
    }

    static float Ancho(string texto, int tam, FontStyle f = FontStyle.Normal) =>
        EstiloHUD.Estilo(tam, f).CalcSize(new GUIContent(texto)).x;

    // ─────────────────────────────── Mira ───────────────────────────────

    void DibujarMira(float W, float H)
    {
        Vector2 c = new Vector2(W * 0.5f, H * 0.5f);
        string prompt = GestorIndicaciones.Instancia != null ? GestorIndicaciones.Instancia.PromptActual : null;
        string ayuda = manipulador != null ? manipulador.TextoAyuda : null;
        string orden = comandante != null ? comandante.Pista : null;
        bool hayAccion = !string.IsNullOrEmpty(prompt) || !string.IsNullOrEmpty(ayuda);
        // punto de mira con un borde oscuro: se ve sobre fondos claros y oscuros
        EstiloHUD.Punto(c, hayAccion ? 4f : 3f, new Color(0f, 0f, 0f, 0.6f));
        EstiloHUD.Punto(c, hayAccion ? 2.6f : 1.8f, hayAccion ? new Color(1f, 0.77f, 0.35f) : Blanco);

        float y = c.y + 34f;
        foreach (string t in new[] { prompt, ayuda, orden })
        {
            if (string.IsNullOrEmpty(t)) continue;
            string rico = Teclas(t);
            float w = Ancho(System.Text.RegularExpressions.Regex.Replace(rico, "<[^>]+>", ""), 16) + 140f;
            Texto(new Rect(0f, y, W, 24f), rico, 16, TextAnchor.MiddleCenter, Blanco);
            y += 30f;
        }
    }

    // ─────────────────────────────── Vida y aliento ───────────────────────────────

    void DibujarVitales(float H)
    {
        if (salud == null) return;
        float x = 32f, y = H - 46f, ancho = 220f;
        float p = salud.PorcentajeVida;

        // vida: número + barra fina
        Color cv = p < 0.3f ? Color.Lerp(new Color(1f, 0.25f, 0.2f), Blanco, Mathf.PingPong(Time.time * 2f, 0.4f)) : Blanco;
        Texto(new Rect(x, y - 30f, 80f, 26f), Mathf.CeilToInt(salud.VidaActual).ToString(), 22, TextAnchor.MiddleLeft, cv, FontStyle.Bold);
        EstiloHUD.Panel(new Rect(x, y, ancho, 4f), new Color(1f, 1f, 1f, 0.16f));
        if (vidaMostrada > p) EstiloHUD.Panel(new Rect(x, y, ancho * vidaMostrada, 4f), new Color(1f, 0.55f, 0.5f, 0.6f));
        EstiloHUD.Panel(new Rect(x, y, Mathf.Max(4f, ancho * p), 4f), p < 0.3f ? new Color(1f, 0.3f, 0.25f) : Blanco);

        SistemaEstamina e = fp != null ? fp.Estamina : null;
        if (e != null)
        {
            EstiloHUD.Panel(new Rect(x, y + 10f, ancho * 0.7f, 2f), new Color(1f, 1f, 1f, 0.14f));
            EstiloHUD.Panel(new Rect(x, y + 10f, Mathf.Max(2f, ancho * 0.7f * e.Porcentaje), 2f),
                e.EstaAgotado ? new Color(0.6f, 0.6f, 0.62f) : new Color(0.55f, 0.8f, 1f));
        }
    }

    // ─────────────────────────────── Lo que llevas ───────────────────────────────

    void DibujarEquipo(float W, float H)
    {
        ControladorExtintor ext = GetComponent<ControladorExtintor>();
        HerramientaContundente tubo = GetComponent<HerramientaContundente>();
        List<(string tecla, string texto, bool activo)> partes = new List<(string, string, bool)>();

        if (ext != null && ext.TieneExtintor) partes.Add(("1", $"Extintor  {Mathf.RoundToInt(ext.PorcentajeCarga * 100f)}%", ext.EstaActivaEnMano));
        if (tubo != null && tubo.EstaPoseida) partes.Add(("2", "Barra", tubo.EstaActivaEnMano));
        if (inventario != null && inventario.Botiquines > 0) partes.Add(("3", $"Botiquín ×{inventario.Botiquines}", false));
        if (inventario != null && inventario.Comida > 0) partes.Add(("4", $"Comida ×{inventario.Comida}", false));
        if (linterna != null && linterna.Tiene) partes.Add(("L", $"Linterna  {Mathf.RoundToInt(linterna.Bateria * 100f)}%", linterna.Encendida));
        if (AyudanteNPC.Grupo.Count > 0) partes.Add(("", $"Grupo  {AyudanteNPC.Grupo.Count}", false));
        if (partes.Count == 0) return;

        // de derecha a izquierda, una línea por objeto (lo activo en blanco, lo demás gris claro)
        float y = H - 40f;
        for (int i = partes.Count - 1; i >= 0; i--)
        {
            var (tecla, texto, activo) = partes[i];
            string t = (tecla.Length > 0 ? $"<b><color={Ambar}>{tecla}</color></b>   " : "") + texto;
            Texto(new Rect(W - 432f, y, 400f, 22f), t, activo ? 16 : 14, TextAnchor.MiddleRight, activo ? Blanco : Gris, activo ? FontStyle.Bold : FontStyle.Normal);
            y -= 22f;
        }
    }

    void DibujarCronometroEvacuacion(float W)
    {
        if (GestorEmergencia.Instancia == null || !GestorEmergencia.Instancia.EmergenciaIniciada) return;
        GestorSimulacro sim = GestorSimulacro.Instancia;
        if (sim == null || sim.SimulacroFinalizado || sim.TiempoLimiteSegundos <= 0f) return;

        float rem = Mathf.Max(0f, sim.TiempoLimiteSegundos - sim.TiempoEvacuacion);
        string cronometro = $"{Mathf.FloorToInt(rem / 60f):00}:{Mathf.FloorToInt(rem % 60f):00}";
        bool critico = rem < 60f;
        Color col = critico
            ? Color.Lerp(new Color(1f, 0.28f, 0.25f), Blanco, Mathf.PingPong(Time.time * 3f, 0.45f))
            : new Color(1f, 0.82f, 0.32f);

        float x = W - 266f;
        EstiloHUD.Panel(new Rect(x, 22f, 240f, 54f), new Color(0.05f, 0.07f, 0.11f, 0.80f));
        Texto(new Rect(x, 26f, 240f, 18f), "TIEMPO PARA EVACUAR", 11, TextAnchor.MiddleCenter, Gris, FontStyle.Bold);
        Texto(new Rect(x, 44f, 240f, 28f), cronometro, 24, TextAnchor.MiddleCenter, col, FontStyle.Bold);
    }

    // ─────────────────────────────── TAB ───────────────────────────────

    void DibujarPanel(float W, float H)
    {
        float x = 40f, y = 160f;   // arriba queda el objetivo de la historia
        GestorSimulacro sim = GestorSimulacro.Instancia;

        float alto = 28f + 8 * 23f; // CONTROLES
        if (sim != null && sim.EmergenciaActiva)
        {
            alto += 28f + 3 * 24f + 14f;
            if (sim.Misiones != null)
            {
                int mVisibles = 0;
                foreach (MisionBase m in sim.Misiones) if (m != null) mVisibles++;
                alto += 14f + 28f + mVisibles * 24f;
            }
        }
        if (AyudanteNPC.Grupo.Count > 0)
        {
            int gVisibles = 0;
            foreach (AyudanteNPC a in AyudanteNPC.Grupo) if (a != null && a.Npc != null) gVisibles++;
            alto += 28f + gVisibles * 24f + 14f;
        }

        Rect fondo = new Rect(x - 20f, y - 16f, 590f, alto + 28f);
        EstiloHUD.Panel(fondo, new Color(0.02f, 0.03f, 0.05f, 0.56f));
        EstiloHUD.Panel(new Rect(fondo.x, fondo.y, 2f, fondo.height), new Color(1f, 0.77f, 0.35f, 0.55f));
        if (sim != null && sim.EmergenciaActiva)
        {
            Titulo(x, ref y, "EVACUACIÓN", sim.FormatearTiempo(sim.TiempoEvacuacion));
            Linea(x, ref y, $"Puntuación   <color={Ambar}>{sim.PuntuacionTotal} pts</color>  (Decano 100 · Seg 60 · Doc/Adm 50 · Limp 40 · Alum 30)", sim.PuntuacionTotal > 0 ? 1 : 0);
            Linea(x, ref y, $"En el patio   {sim.PersonasEvacuadasTotal} / {sim.TotalPersonasRegistradas}", 0);
            Linea(x, ref y, $"Rescatados   {sim.PersonasEspecialesSalvadas} / {sim.MetaPersonasASalvar}", sim.PersonasEspecialesSalvadas >= sim.MetaPersonasASalvar ? 1 : 0);
            IReadOnlyList<MisionBase> misiones = sim.Misiones;
            if (misiones != null)
            {
                y += 14f;
                Titulo(x, ref y, "MISIONES", null);
                foreach (MisionBase m in misiones)
                {
                    if (m == null) continue;
                    int estado = m.Estado == EstadoMision.Completada ? 1 : m.Estado == EstadoMision.Fallida ? -1 : 0;
                    Linea(x, ref y, $"{m.Titulo}   <color=#b9bcbf>{m.ObtenerProgresoTexto()}</color>", estado);
                }
            }
            y += 14f;
        }

        if (AyudanteNPC.Grupo.Count > 0)
        {
            Titulo(x, ref y, "GRUPO", $"{AyudanteNPC.Grupo.Count} / {AyudanteNPC.MaximoGrupo}");
            foreach (AyudanteNPC a in AyudanteNPC.Grupo)
            {
                if (a == null || a.Npc == null) continue;
                float v = a.Npc.Salud != null ? a.Npc.Salud.PorcentajeVida : 1f;
                string cv = v > 0.6f ? "#ffffff" : v > 0.3f ? "#ffcc55" : "#ff5a4a";
                Texto(new Rect(x, y, 520f, 24f), $"{a.Npc.NombreVisible}   <color={cv}>{Mathf.RoundToInt(v * 100f)}%</color>   <color=#b9bcbf>{a.DescripcionEstado()}</color>", 15, TextAnchor.MiddleLeft, Blanco);
                y += 24f;
            }
            y += 14f;
        }

        Titulo(x, ref y, "CONTROLES", null);
        string[] controles =
        {
            "[WASD] moverse    [Shift] correr    [Espacio] saltar",
            "[C] agacharse: respiras menos humo",
            "[E] usar · ayudar · revisar    [F] alzar o arrastrar",
            "[Clic izq.] usar herramienta    [Clic der.] lanzar    [Q] guardar",
            "[1] extintor   [2] barra   [3] botiquín   [4] comer",
            "[L] linterna",
            "[G] sumar al grupo    [Z] síganme / esperen    [B] evacuen",
            "[V] orden rápida (mantener: ruleta)",
        };
        foreach (string c in controles)
        {
            Texto(new Rect(x, y, 540f, 22f), Teclas(c), 14, TextAnchor.MiddleLeft, Blanco);
            y += 23f;
        }
    }

    static void Titulo(float x, ref float y, string titulo, string derecha)
    {
        Texto(new Rect(x, y, 300f, 22f), titulo, 12, TextAnchor.MiddleLeft, new Color(1f, 0.77f, 0.35f), FontStyle.Bold);
        if (!string.IsNullOrEmpty(derecha)) Texto(new Rect(x + 140f, y, 200f, 22f), derecha, 13, TextAnchor.MiddleLeft, Gris);
        y += 20f;
        EstiloHUD.Panel(new Rect(x, y, 540f, 1f), new Color(1f, 1f, 1f, 0.18f));
        y += 8f;
    }

    static void Linea(float x, ref float y, string texto, int estado)
    {
        string marca = estado > 0 ? "<color=#7fe08f>✓</color>" : estado < 0 ? "<color=#ff6a55>✗</color>" : "<color=#9a9da0>–</color>";
        Texto(new Rect(x, y, 520f, 24f), $"{marca}   {texto}", 15, TextAnchor.MiddleLeft, estado > 0 ? new Color(0.78f, 0.96f, 0.82f) : Blanco);
        y += 24f;
    }
}
