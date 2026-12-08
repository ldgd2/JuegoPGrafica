using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public enum OpcionOrden
{
    Siganme,
    Esperen,
    IrAlla,
    ForzarPuerta,
    Derribar,
    ApagarFuego,
    Recoger,
    Rescatar,
    Curarme,
    Evacuen
}

/// <summary>
/// Órdenes al grupo y a la gente cercana.
///   [G] mirando a alguien   → pedirle que te acompañe (o despedirlo).
///   [V] tocar               → orden rápida según lo que mires.
///   [V] mantener            → RULETA de órdenes: mueves el ratón hacia la orden y sueltas [V].
///                             La orden la cumple quien tenga la HABILIDAD necesaria
///                             (si nadie del grupo sabe, se suma alguien cercano que sí sepa).
///   [Z] síganme/esperen     [B] salgan solos
/// </summary>
public class ComandanteNPC : MonoBehaviour
{
    enum TipoContexto { Nada, Persona, PersonaHerida, Puerta, Destructible, Objeto, Fuego, Punto }

    struct Contexto
    {
        public TipoContexto tipo;
        public NPCBase persona;
        public PuertaAtascada puerta;
        public IDanable danable;
        public Collider collider;
        public ObjetoLanzable objeto;
        public Fuego fuego;
        public Vector3 punto;
        public float distancia;
    }

    static readonly OpcionOrden[] opcionesRuleta =
    {
        OpcionOrden.Siganme, OpcionOrden.ForzarPuerta, OpcionOrden.Derribar, OpcionOrden.ApagarFuego, OpcionOrden.Recoger,
        OpcionOrden.Curarme, OpcionOrden.Rescatar, OpcionOrden.IrAlla, OpcionOrden.Evacuen, OpcionOrden.Esperen,
    };

    [SerializeField] float alcanceOrdenes = 30f;
    [SerializeField] float alcanceReclutar = 6f;
    [SerializeField] float radioBuscarVoluntarios = 16f;
    [SerializeField] float segundosParaAbrirRuleta = 0.22f;

    Camera camara;
    ControladorPrimeraPersona controlador;
    Contexto ctx;
    Contexto ctxRuleta;
    readonly RaycastHit[] impactos = new RaycastHit[24];
    GUIStyle estiloPanel, estiloPista, estiloOpcion, estiloCentro;
    Texture2D texCirculo;
    bool primerAvisoMostrado;

    float horaPulsoV;
    bool vPresionada;
    bool ruletaAbierta;
    Vector2 seleccion;
    int indiceSeleccionado = -1;

    void Start()
    {
        AyudanteNPC.Grupo.Clear();
        controlador = GetComponent<ControladorPrimeraPersona>();
    }

    void Update()
    {
        if (camara == null) camara = Camera.main;
        if (camara == null || Keyboard.current == null) return;

        bool puedeOrdenar = controlador == null || controlador.enabled;
        if (!puedeOrdenar)
        {
            CerrarRuleta();
            return;
        }

        if (!ruletaAbierta) ctx = DetectarContexto();

        if (Keyboard.current.gKey.wasPressedThisFrame) AccionReclutar();
        if (Keyboard.current.zKey.wasPressedThisFrame) Ejecutar(TodosSiguen() ? OpcionOrden.Esperen : OpcionOrden.Siganme, ctx);
        if (Keyboard.current.bKey.wasPressedThisFrame) Ejecutar(OpcionOrden.Evacuen, ctx);

        ActualizarTeclaV();

        if (!primerAvisoMostrado && GestorEmergencia.Instancia != null && GestorEmergencia.Instancia.EmergenciaIniciada)
        {
            primerAvisoMostrado = true;
            Invoke(nameof(AvisoInicial), 12f);
        }
    }

    void AvisoInicial()
    {
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            "No estás solo: mira a alguien y presiona [G] para que te ayude. Mantén [V] para la ruleta de órdenes.",
            TipoIndicacion.InstruccionControl, 6f);
    }

    // ─────────────────────────────── Ruleta ───────────────────────────────

    void ActualizarTeclaV()
    {
        var v = Keyboard.current.vKey;
        if (v.wasPressedThisFrame)
        {
            vPresionada = true;
            horaPulsoV = Time.unscaledTime;
        }

        if (vPresionada && v.isPressed && !ruletaAbierta && Time.unscaledTime - horaPulsoV >= segundosParaAbrirRuleta)
        {
            ruletaAbierta = true;
            ctxRuleta = ctx;
            seleccion = Vector2.zero;
            indiceSeleccionado = -1;
            if (controlador != null) controlador.BloquearMirada = true;
        }

        if (ruletaAbierta)
        {
            if (Mouse.current != null)
            {
                seleccion += Mouse.current.delta.ReadValue() * 0.6f;
                if (seleccion.magnitude > 150f) seleccion = seleccion.normalized * 150f;
                if (Mouse.current.rightButton.wasPressedThisFrame)
                {
                    CerrarRuleta();
                    vPresionada = false;
                    return;
                }
            }
            indiceSeleccionado = seleccion.magnitude > 35f ? IndicePorAngulo(seleccion) : -1;
        }

        if (vPresionada && v.wasReleasedThisFrame)
        {
            vPresionada = false;
            if (ruletaAbierta)
            {
                int elegido = indiceSeleccionado;
                Contexto c = ctxRuleta;
                CerrarRuleta();
                if (elegido >= 0) Ejecutar(opcionesRuleta[elegido], c);
            }
            else
            {
                OrdenRapida();
            }
        }
    }

    void CerrarRuleta()
    {
        if (!ruletaAbierta) return;
        ruletaAbierta = false;
        if (controlador != null) controlador.BloquearMirada = false;
    }

    static int IndicePorAngulo(Vector2 v)
    {
        // 0 arriba, en sentido horario.
        float ang = Mathf.Atan2(v.x, v.y) * Mathf.Rad2Deg;
        if (ang < 0f) ang += 360f;
        float sector = 360f / opcionesRuleta.Length;
        return Mathf.FloorToInt(((ang + sector * 0.5f) % 360f) / sector);
    }

    void OrdenRapida()
    {
        switch (ctx.tipo)
        {
            case TipoContexto.Puerta: Ejecutar(OpcionOrden.ForzarPuerta, ctx); break;
            case TipoContexto.Destructible: Ejecutar(OpcionOrden.Derribar, ctx); break;
            case TipoContexto.Objeto: Ejecutar(OpcionOrden.Recoger, ctx); break;
            case TipoContexto.Fuego: Ejecutar(OpcionOrden.ApagarFuego, ctx); break;
            case TipoContexto.PersonaHerida: Ejecutar(OpcionOrden.Rescatar, ctx); break;
            case TipoContexto.Punto: Ejecutar(OpcionOrden.IrAlla, ctx); break;
            default:
                Avisar("Apunta a algo y toca [V], o mantén [V] para abrir la ruleta de órdenes.");
                break;
        }
    }

    // ─────────────────────────────── Habilidades ───────────────────────────────

    static Habilidad Requisito(OpcionOrden o)
    {
        switch (o)
        {
            case OpcionOrden.ForzarPuerta: return Habilidad.AbrirPuertas | Habilidad.Fuerza;
            case OpcionOrden.Derribar: return Habilidad.Demolicion | Habilidad.Herramientas | Habilidad.Fuerza;
            case OpcionOrden.ApagarFuego: return Habilidad.Extincion | Habilidad.Herramientas;
            case OpcionOrden.Curarme: return Habilidad.PrimerosAuxilios;
            default: return Habilidad.Ninguna;
        }
    }

    static string TextoRequisito(OpcionOrden o)
    {
        switch (o)
        {
            case OpcionOrden.ForzarPuerta: return "Abrir puertas / Fuerza";
            case OpcionOrden.Derribar: return "Demolición / Herramientas / Fuerza";
            case OpcionOrden.ApagarFuego: return "Extinción / Herramientas o extintor";
            case OpcionOrden.Curarme: return "Primeros auxilios";
            default: return "Cualquiera";
        }
    }

    static string NombreOpcion(OpcionOrden o)
    {
        switch (o)
        {
            case OpcionOrden.Siganme: return "¡Síganme!";
            case OpcionOrden.Esperen: return "¡Esperen aquí!";
            case OpcionOrden.IrAlla: return "¡Vayan allá!";
            case OpcionOrden.ForzarPuerta: return "Forzar puerta";
            case OpcionOrden.Derribar: return "Derribar / Lanzar";
            case OpcionOrden.ApagarFuego: return "Apagar fuego";
            case OpcionOrden.Recoger: return "Recoger objeto";
            case OpcionOrden.Rescatar: return "Rescatar herido";
            case OpcionOrden.Curarme: return "¡Cúrenme!";
            case OpcionOrden.Evacuen: return "¡Salgan solos!";
        }
        return "";
    }

    static bool Capaz(NPCBase n, OpcionOrden o)
    {
        Habilidad req = Requisito(o);
        if (req == Habilidad.Ninguna) return true;
        IdentidadPersona id = n.GetComponent<IdentidadPersona>();
        if (id != null && (id.Habilidades & req) != 0) return true;
        if (o == OpcionOrden.ApagarFuego)
        {
            InventarioPersona inv = n.GetComponent<InventarioPersona>();
            return inv != null && inv.TieneExtintor && inv.LitrosExtintor > 0.05f;
        }
        return false;
    }

    /// <summary>¿El objetivo que apuntas sirve para esta orden?</summary>
    static bool ObjetivoValido(OpcionOrden o, Contexto c, out string falta)
    {
        falta = "";
        switch (o)
        {
            case OpcionOrden.ForzarPuerta:
                falta = "apunta a una puerta trabada";
                return c.tipo == TipoContexto.Puerta;
            case OpcionOrden.Derribar:
                falta = "apunta a un escombro, pared o puerta";
                return c.tipo == TipoContexto.Destructible || c.tipo == TipoContexto.Puerta;
            case OpcionOrden.ApagarFuego:
                falta = "apunta a un fuego";
                return c.tipo == TipoContexto.Fuego;
            case OpcionOrden.Recoger:
                falta = "apunta a un objeto suelto";
                return c.tipo == TipoContexto.Objeto;
            case OpcionOrden.Rescatar:
                falta = "apunta a un herido";
                return c.tipo == TipoContexto.PersonaHerida;
            case OpcionOrden.IrAlla:
                falta = "apunta al piso";
                return c.tipo == TipoContexto.Punto || c.punto != Vector3.zero;
        }
        return true;
    }

    int CapacesEnGrupo(OpcionOrden o)
    {
        int n = 0;
        foreach (AyudanteNPC a in AyudanteNPC.Grupo)
        {
            if (a != null && a.Npc != null && a.Npc.EstaVivo && Capaz(a.Npc, o)) n++;
        }
        return n;
    }

    NPCBase BuscarVoluntario(OpcionOrden o, Vector3 cerca)
    {
        NPCBase mejor = null;
        float mejorD = radioBuscarVoluntarios;
        foreach (NPCBase n in FindObjectsByType<NPCBase>())
        {
            if (n == null || !n.EstaVivo || n.NecesitaAyuda || n.EstadoActual == EstadoNPC.ASalvo) continue;
            if (n.GetComponent<AyudanteNPC>() != null) continue;
            CaidaNPC caida = n.GetComponent<CaidaNPC>();
            if (caida != null && caida.Cayendo) continue;
            if (!Capaz(n, o)) continue;
            float d = Vector3.Distance(n.transform.position, cerca);
            if (d < mejorD) { mejorD = d; mejor = n; }
        }
        return mejor;
    }

    // ─────────────────────────────── Ejecución ───────────────────────────────

    void Ejecutar(OpcionOrden o, Contexto c)
    {
        if (!ObjetivoValido(o, c, out string falta))
        {
            Avisar($"«{NombreOpcion(o)}»: {falta}.");
            return;
        }

        List<AyudanteNPC> grupo = GrupoVivo();
        bool requiereHabilidad = Requisito(o) != Habilidad.Ninguna;
        bool ordenDeGrupo = o == OpcionOrden.Siganme || o == OpcionOrden.Esperen || o == OpcionOrden.Evacuen || o == OpcionOrden.IrAlla;

        if (ordenDeGrupo && grupo.Count == 0)
        {
            Avisar("No tienes a nadie en tu grupo. Mira a una persona y presiona [G].");
            return;
        }

        List<AyudanteNPC> capaces = grupo.FindAll(a => Capaz(a.Npc, o));
        if (o == OpcionOrden.Derribar && grupo.Exists(a => a.Cargando))
        {
            AyudanteNPC lanzador = grupo.Find(a => a.Cargando);
            if (!capaces.Contains(lanzador)) capaces.Add(lanzador);
        }

        // Nadie del grupo sabe: "¿Alguien sabe…?" y se suma un voluntario cercano que sí sepa.
        if (capaces.Count == 0 && !ordenDeGrupo)
        {
            NPCBase voluntario = BuscarVoluntario(o, transform.position);
            AyudanteNPC nuevo = voluntario != null ? AyudanteNPC.Reclutar(voluntario, transform) : null;
            if (nuevo == null)
            {
                Avisar(requiereHabilidad
                    ? $"Nadie cerca sabe hacerlo ({TextoRequisito(o)})."
                    : "No tienes a nadie en tu grupo. Mira a una persona y presiona [G].");
                return;
            }
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                $"Tú: «¿Alguien sabe? ¡{NombreOpcion(o)}!»  —  {voluntario.NombreVisible}: «¡Yo sé!»",
                TipoIndicacion.Informativa, 3f);
            capaces.Add(nuevo);
        }

        switch (o)
        {
            case OpcionOrden.Siganme:
                foreach (AyudanteNPC a in grupo) if (a.Orden != OrdenAyudante.Escoltar) a.OrdenSeguir();
                Avisar("Tú: «¡Síganme!»");
                break;
            case OpcionOrden.Esperen:
                foreach (AyudanteNPC a in grupo) if (a.Orden != OrdenAyudante.Escoltar) a.OrdenEsperar();
                Avisar("Tú: «¡Esperen aquí!»");
                break;
            case OpcionOrden.Evacuen:
                foreach (AyudanteNPC a in grupo) if (a.Orden != OrdenAyudante.Escoltar) a.Liberar(evacuar: true);
                Avisar("Tú: «¡Salgan del edificio, vayan al patio!» (irán solos por la ruta que conozcan)");
                break;
            case OpcionOrden.IrAlla:
                for (int i = 0; i < grupo.Count; i++)
                {
                    float ang = i * Mathf.PI * 2f / grupo.Count;
                    grupo[i].OrdenIrA(c.punto + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * (grupo.Count > 1 ? 1.2f : 0f));
                }
                break;
            case OpcionOrden.ForzarPuerta:
                foreach (AyudanteNPC a in capaces) a.OrdenForzarPuerta(c.puerta);
                break;
            case OpcionOrden.Derribar:
            {
                IDanable objetivo = c.danable ?? c.puerta;
                AyudanteNPC lanzador = capaces.Find(a => a.Cargando);
                if (lanzador != null) lanzador.OrdenGolpear(objetivo, c.collider);
                else foreach (AyudanteNPC a in capaces) a.OrdenGolpear(objetivo, c.collider);
                break;
            }
            case OpcionOrden.ApagarFuego:
                MasCercano(capaces, c.punto, a => true)?.OrdenApagar(c.fuego);
                break;
            case OpcionOrden.Recoger:
                MasCercano(capaces, c.punto, a => !a.Cargando)?.OrdenRecoger(c.objeto);
                break;
            case OpcionOrden.Rescatar:
                MasCercano(capaces, c.punto, a => a.Orden != OrdenAyudante.Escoltar)?.OrdenRescatar(c.persona);
                break;
            case OpcionOrden.Curarme:
                MasCercano(capaces, transform.position, a => true)?.OrdenCurarJugador();
                break;
        }
    }

    // ─────────────────────────────── Detección ───────────────────────────────

    Contexto DetectarContexto()
    {
        Contexto c = new Contexto { tipo = TipoContexto.Nada };
        Ray rayo = new Ray(camara.transform.position, camara.transform.forward);
        int n = Physics.RaycastNonAlloc(rayo, impactos, alcanceOrdenes, ~0, QueryTriggerInteraction.Collide);
        System.Array.Sort(impactos, 0, n, Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance)));

        for (int i = 0; i < n; i++)
        {
            RaycastHit h = impactos[i];
            Collider col = h.collider;
            if (col == null || col.transform.IsChildOf(transform)) continue;

            Fuego f = col.GetComponentInParent<Fuego>();
            if (f != null && f.Encendido)
            {
                return new Contexto { tipo = TipoContexto.Fuego, fuego = f, punto = h.point, distancia = h.distance };
            }
            if (col.isTrigger) continue;
            if (col.gameObject.name == "Baranda_Invisible") continue;

            NPCBase p = col.GetComponentInParent<NPCBase>();
            if (p != null)
            {
                if (!p.EstaVivo) return c;
                return new Contexto
                {
                    tipo = p.NecesitaAyuda ? TipoContexto.PersonaHerida : TipoContexto.Persona,
                    persona = p, punto = h.point, distancia = h.distance
                };
            }

            PuertaAtascada pa = col.GetComponentInParent<PuertaAtascada>();
            if (pa != null && !pa.AbiertaPorFuerza && !pa.PasoDesbloqueado)
            {
                return new Contexto { tipo = TipoContexto.Puerta, puerta = pa, collider = col, punto = h.point, distancia = h.distance };
            }

            ObjetoLanzable o = col.GetComponentInParent<ObjetoLanzable>();
            if (o != null && !o.EnManos && o.Cuerpo != null && !o.Cuerpo.isKinematic)
            {
                return new Contexto { tipo = TipoContexto.Objeto, objeto = o, collider = col, punto = h.point, distancia = h.distance };
            }

            IDanable d = col.GetComponent<IDanable>() ?? col.GetComponentInParent<IDanable>();
            if (d != null && d.EstaVivo && !(d is SaludBase s && s.GetComponent<NPCBase>() != null))
            {
                return new Contexto { tipo = TipoContexto.Destructible, danable = d, collider = col, punto = h.point, distancia = h.distance };
            }

            if (h.normal.y > 0.6f)
            {
                return new Contexto { tipo = TipoContexto.Punto, punto = h.point, distancia = h.distance };
            }
            return c;
        }
        return c;
    }

    void AccionReclutar()
    {
        if (ctx.persona == null || ctx.distancia > alcanceReclutar)
        {
            Avisar("Acércate y mira directamente a una persona para pedirle ayuda con [G].");
            return;
        }

        AyudanteNPC existente = ctx.persona.GetComponent<AyudanteNPC>();
        if (existente != null)
        {
            existente.Liberar(evacuar: false);
            Avisar($"{ctx.persona.NombreVisible} deja el grupo y sale por su cuenta.");
            return;
        }
        if (ctx.persona.NecesitaAyuda)
        {
            Avisar($"{ctx.persona.NombreVisible} necesita ayuda: auxílialo con [E] o usa la ruleta → Rescatar herido.");
            return;
        }
        if (ctx.persona.EstadoActual == EstadoNPC.ASalvo)
        {
            Avisar($"{ctx.persona.NombreVisible} ya está a salvo.");
            return;
        }
        if (AyudanteNPC.Grupo.Count >= AyudanteNPC.MaximoGrupo)
        {
            Avisar($"Tu grupo ya está lleno ({AyudanteNPC.MaximoGrupo}). Despide a alguien con [G].");
            return;
        }
        AyudanteNPC.Reclutar(ctx.persona, transform);
    }

    bool TodosSiguen()
    {
        List<AyudanteNPC> g = GrupoVivo();
        return g.Count > 0 && g.TrueForAll(a => a.Orden == OrdenAyudante.Seguir || a.Orden == OrdenAyudante.Escoltar);
    }

    static List<AyudanteNPC> GrupoVivo()
    {
        AyudanteNPC.Grupo.RemoveAll(a => a == null || a.Npc == null || !a.Npc.EstaVivo);
        return new List<AyudanteNPC>(AyudanteNPC.Grupo);
    }

    static AyudanteNPC MasCercano(List<AyudanteNPC> lista, Vector3 punto, System.Predicate<AyudanteNPC> filtro)
    {
        AyudanteNPC mejor = null;
        float mejorD = float.MaxValue;
        foreach (AyudanteNPC a in lista)
        {
            if (a == null || !filtro(a)) continue;
            float d = Vector3.Distance(a.transform.position, punto);
            if (d < mejorD) { mejorD = d; mejor = a; }
        }
        if (mejor == null)
        {
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion("Nadie que sepa está libre para eso.", TipoIndicacion.Advertencia, 2.5f);
        }
        return mejor;
    }

    static void Avisar(string texto)
    {
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(texto, TipoIndicacion.InstruccionControl, 3f);
    }

    // ─────────────────────────────── HUD ───────────────────────────────

    static string Iniciales(IdentidadPersona id)
    {
        if (id == null) return "";
        string s = "";
        if (id.Tiene(Habilidad.AbrirPuertas)) s += "<color=#ffd34d>[Puertas]</color>";
        if (id.Tiene(Habilidad.Demolicion)) s += "<color=#ff9a4d>[Demolición]</color>";
        if (id.Tiene(Habilidad.Herramientas)) s += "<color=#9fe6ff>[Herram.]</color>";
        if (id.Tiene(Habilidad.PrimerosAuxilios)) s += "<color=#ff6b6b>[Auxilios]</color>";
        if (id.Tiene(Habilidad.Extincion)) s += "<color=#7cc7ff>[Extinción]</color>";
        if (id.Tiene(Habilidad.Fuerza)) s += "<color=#c0ff7c>[Fuerza]</color>";
        return s;
    }

    /// <summary>Orden disponible según lo que miras (la dibuja el HUD bajo la mira).</summary>
    public string Pista => ruletaAbierta ? null : TextoPista();

    string TextoPista()
    {
        if (ctx.tipo == TipoContexto.Persona && ctx.distancia <= alcanceReclutar)
        {
            IdentidadPersona id = ctx.persona.GetComponent<IdentidadPersona>();
            string hab = id != null ? (string.IsNullOrEmpty(id.Situacion) ? "" : id.Situacion + "  ·  ") + id.TextoHabilidades() + "  ·  " + id.TextoResistencia : "";
            return ctx.persona.GetComponent<AyudanteNPC>() != null
                ? $"[G] Despedir a {ctx.persona.NombreVisible}   <size=14>({hab})</size>"
                : $"[G] «¡{ctx.persona.NombreVisible}, ven conmigo!»   <size=14>({hab})</size>";
        }
        if (AyudanteNPC.Grupo.Count == 0) return "";
        switch (ctx.tipo)
        {
            case TipoContexto.PersonaHerida: return "[V] Rescatar herido   ·   mantén [V]: ruleta";
            case TipoContexto.Puerta: return "[V] Forzar puerta   ·   mantén [V]: ruleta";
            case TipoContexto.Destructible: return "[V] Derribar   ·   mantén [V]: ruleta";
            case TipoContexto.Objeto: return $"[V] Recoger {ctx.objeto.NombreObjeto}   ·   mantén [V]: ruleta";
            case TipoContexto.Fuego: return "[V] Apagar fuego   ·   mantén [V]: ruleta";
        }
        return "";
    }

    void PrepararEstilos()
    {
        if (estiloPanel != null) return;
        estiloPanel = new GUIStyle(GUI.skin.label) { fontSize = 14, richText = true };
        estiloPista = new GUIStyle(GUI.skin.label) { fontSize = 17, alignment = TextAnchor.MiddleCenter, richText = true };
        estiloOpcion = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleCenter, richText = true, wordWrap = true };
        estiloCentro = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleCenter, richText = true, wordWrap = true };

        const int n = 256;
        texCirculo = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(n / 2f, n / 2f)) / (n / 2f);
            float a = d > 1f ? 0f : Mathf.Lerp(0.75f, 0.45f, d) * Mathf.Clamp01((1f - d) * 30f);
            texCirculo.SetPixel(x, y, new Color(0f, 0f, 0f, a));
        }
        texCirculo.Apply();
    }

    void OnGUI()
    {
        if (EstiloHUD.Oculto) return;
        EscalaUI.Aplicar();
        PrepararEstilos();

        if (ruletaAbierta)
        {
            DibujarRuleta();
        }
        else
        {
            string pista = TextoPista();
            if (!string.IsNullOrEmpty(pista) && !GestorIndicaciones.HUDExterno)
            {
                Rect r = new Rect(0, EscalaUI.Alto * 0.58f, EscalaUI.Ancho, 28);
                GUI.color = Color.white;
                GUI.Label(r, $"<color=#9fe6ff>{pista}</color>", estiloPista);
            }
        }

        List<AyudanteNPC> grupo = AyudanteNPC.Grupo;
        if (grupo.Count == 0 || GestorIndicaciones.HUDExterno) return;   // el grupo se ve con [TAB]

        float ancho = 430f, alto = 46f + grupo.Count * 40f;
        Rect panel = new Rect(EscalaUI.Ancho - ancho - 14f, EscalaUI.Alto - alto - 56f, ancho, alto);
        EstiloHUD.Panel(panel, EstiloHUD.Fondo);
        GUI.color = Color.white;

        GUI.Label(new Rect(panel.x + 10, panel.y + 4, ancho, 22), $"<b>TU GRUPO ({grupo.Count}/{AyudanteNPC.MaximoGrupo})</b>", estiloPanel);
        for (int i = 0; i < grupo.Count; i++)
        {
            AyudanteNPC a = grupo[i];
            if (a == null || a.Npc == null) continue;
            float vida = a.Npc.Salud != null ? a.Npc.Salud.PorcentajeVida : 1f;
            string colorVida = vida > 0.6f ? "#7CFC7C" : vida > 0.3f ? "#FFD34D" : "#FF5A5A";
            float y = panel.y + 26 + i * 40;
            GUI.Label(new Rect(panel.x + 10, y, ancho, 22),
                $"<color={colorVida}>■ {Mathf.RoundToInt(vida * 100)}%</color>  {a.Npc.NombreVisible} — <i>{a.DescripcionEstado()}</i>", estiloPanel);
            GUI.Label(new Rect(panel.x + 30, y + 17, ancho, 20), $"<size=12>{Iniciales(a.Npc.GetComponent<IdentidadPersona>())}</size>", estiloPanel);
        }
        GUI.Label(new Rect(panel.x + 10, panel.y + alto - 20, ancho, 22),
            "<size=12>[V] orden rápida · mantén [V] ruleta · [Z] seguir/esperar · [B] evacuar · [G] despedir</size>", estiloPanel);
    }

    void DibujarRuleta()
    {
        float w = EscalaUI.Ancho, h = EscalaUI.Alto;
        Vector2 centro = new Vector2(w * 0.5f, h * 0.5f);
        float radio = h * 0.27f;

        GUI.color = Color.white;
        GUI.DrawTexture(new Rect(centro.x - radio * 1.45f, centro.y - radio * 1.45f, radio * 2.9f, radio * 2.9f), texCirculo);

        float sector = 360f / opcionesRuleta.Length;
        for (int i = 0; i < opcionesRuleta.Length; i++)
        {
            OpcionOrden o = opcionesRuleta[i];
            float ang = i * sector * Mathf.Deg2Rad;
            Vector2 pos = centro + new Vector2(Mathf.Sin(ang), -Mathf.Cos(ang)) * radio;

            bool valido = ObjetivoValido(o, ctxRuleta, out string falta);
            int capaces = CapacesEnGrupo(o);
            bool voluntario = capaces == 0 && Requisito(o) != Habilidad.Ninguna && BuscarVoluntario(o, transform.position) != null;
            bool disponible = valido && (capaces > 0 || voluntario ||
                (Requisito(o) == Habilidad.Ninguna && (AyudanteNPC.Grupo.Count > 0 || BuscarVoluntario(o, transform.position) != null)));

            string detalle;
            if (!valido) detalle = $"<color=#999999>{falta}</color>";
            else if (Requisito(o) == Habilidad.Ninguna) detalle = $"<color=#bbbbbb>{AyudanteNPC.Grupo.Count} en el grupo</color>";
            else if (capaces > 0) detalle = $"<color=#7CFC7C>{capaces} saben · {TextoRequisito(o)}</color>";
            else if (voluntario) detalle = "<color=#FFD34D>alguien cerca sabe</color>";
            else detalle = $"<color=#ff7070>nadie sabe · {TextoRequisito(o)}</color>";

            bool sel = i == indiceSeleccionado;
            Rect caja = new Rect(pos.x - 105f, pos.y - 30f, 210f, 60f);
            GUI.color = sel ? new Color(1f, 0.82f, 0.25f, 0.95f) : new Color(0.08f, 0.08f, 0.1f, disponible ? 0.9f : 0.6f);
            GUI.DrawTexture(caja, Texture2D.whiteTexture);
            GUI.color = Color.white;
            string colorTitulo = sel ? "#111111" : (disponible ? "#ffffff" : "#777777");
            GUI.Label(caja, $"<b><color={colorTitulo}>{NombreOpcion(o)}</color></b>\n<size=11>{detalle}</size>", estiloOpcion);
        }

        // Centro: objetivo apuntado y cursor de selección
        string objetivo = ctxRuleta.tipo switch
        {
            TipoContexto.Puerta => "Objetivo: puerta trabada",
            TipoContexto.Destructible => "Objetivo: escombro / pared",
            TipoContexto.Objeto => $"Objetivo: {ctxRuleta.objeto.NombreObjeto}",
            TipoContexto.Fuego => "Objetivo: fuego",
            TipoContexto.PersonaHerida => $"Objetivo: {ctxRuleta.persona.NombreVisible}",
            TipoContexto.Persona => $"Objetivo: {ctxRuleta.persona.NombreVisible}",
            TipoContexto.Punto => "Objetivo: ese lugar",
            _ => "Sin objetivo",
        };
        GUI.Label(new Rect(centro.x - 120f, centro.y - 34f, 240f, 68f),
            $"<b>ÓRDENES</b>\n<size=12>{objetivo}</size>\n<size=11><color=#bbbbbb>suelta [V] · clic der. cancela</color></size>", estiloCentro);

        Vector2 cursor = centro + new Vector2(seleccion.x, -seleccion.y) * (radio * 0.55f / 150f);
        GUI.color = new Color(1f, 0.82f, 0.25f, 1f);
        GUI.DrawTexture(new Rect(cursor.x - 5f, cursor.y - 5f, 10f, 10f), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    void OnDisable()
    {
        if (controlador != null) controlador.BloquearMirada = false;
    }
}
