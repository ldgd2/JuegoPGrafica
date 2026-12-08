using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Lo que lleva encima cada persona: extintor (con su carga), tubo/barra de metal, botiquines y comida.
/// - Los objetos chicos (botiquines y comida) ocupan espacio: sin mochila caben 3, con mochila 8.
/// - En un NPC son solo datos: al tomar su control, pasan a ser tuyos.
/// - En el jugador, el extintor y el tubo son las herramientas reales; [3]/[H] usa un botiquín y [4]/[J] come.
/// - Al morir, todo queda en el cuerpo (<see cref="CuerpoSaqueable"/>) y se puede recoger con [E] (incluida la mochila).
/// </summary>
public class InventarioPersona : MonoBehaviour
{
    public const int CapacidadSinMochila = 3;
    public const int CapacidadConMochila = 8;

    public bool TieneExtintor;
    public float LitrosExtintor;
    public float CapacidadExtintor = 6f;
    public bool TieneTubo;
    public int Botiquines;
    public int Comida;
    public bool TieneMochila;

    const float CuracionBotiquin = 50f;
    const float CuracionComida = 12f;
    const float EstaminaComida = 60f;
    bool esJugador;

    public bool EstaVacio => !TieneExtintor && !TieneTubo && Botiquines <= 0 && Comida <= 0 && !TieneMochila;
    public int Capacidad => TieneMochila ? CapacidadConMochila : CapacidadSinMochila;
    public int Ocupado => Botiquines + Comida;
    public int Libre => Mathf.Max(0, Capacidad - Ocupado);

    void Awake()
    {
        esJugador = GetComponent<ControladorPrimeraPersona>() != null;
    }

    /// <summary>Equipo inicial al azar según el rol.</summary>
    public void GenerarAlAzar(bool docente)
    {
        IdentidadPersona id = GetComponent<IdentidadPersona>();
        TieneMochila = id != null && id.TieneMochila;
        TieneExtintor = Random.value < (docente ? 0.5f : 0.18f);
        if (TieneExtintor)
        {
            CapacidadExtintor = 6f;
            LitrosExtintor = CapacidadExtintor * Random.Range(0.55f, 1f);
        }
        TieneTubo = !docente && Random.value < 0.12f;
        Botiquines = Random.value < (docente ? 0.9f : 0.28f) ? 1 : 0;
        // Quien lleva mochila suele llevar algo de comer.
        Comida = Mathf.Min(Libre, TieneMochila ? Random.Range(0, 3) : (Random.value < 0.25f ? 1 : 0));
    }

    public void CopiarDe(InventarioPersona o)
    {
        TieneExtintor = o.TieneExtintor;
        LitrosExtintor = o.LitrosExtintor;
        CapacidadExtintor = o.CapacidadExtintor;
        TieneTubo = o.TieneTubo;
        Botiquines = o.Botiquines;
        Comida = o.Comida;
        TieneMochila = o.TieneMochila;
    }

    public string Resumen()
    {
        return DatosInventario.ResumenDe(TieneExtintor, LitrosExtintor, CapacidadExtintor, TieneTubo, Botiquines, Comida, TieneMochila);
    }

    /// <summary>Intenta guardar un objeto chico. Devuelve false si no hay espacio.</summary>
    public bool Guardar(TipoProvision tipo)
    {
        if (Libre <= 0) return false;
        if (tipo == TipoProvision.Botiquin) Botiquines++;
        else Comida++;
        return true;
    }

    // ─────────────────────────────── Jugador ───────────────────────────────

    /// <summary>Lee el estado real de las herramientas del jugador hacia estos datos.</summary>
    public void SincronizarDesdeHerramientas()
    {
        ControladorExtintor ext = GetComponent<ControladorExtintor>();
        TieneExtintor = ext != null && ext.TieneExtintor;
        LitrosExtintor = TieneExtintor ? ext.CombustibleActualLitros : 0f;
        CapacidadExtintor = ext != null ? ext.CapacidadMaximaLitros : 6f;
        HerramientaContundente tubo = GetComponent<HerramientaContundente>();
        TieneTubo = tubo != null && tubo.EstaPoseida;
    }

    /// <summary>Entrega las herramientas reales al jugador según estos datos.</summary>
    public void AplicarAHerramientas()
    {
        ControladorExtintor ext = GetComponent<ControladorExtintor>();
        if (TieneExtintor)
        {
            if (ext == null) ext = gameObject.AddComponent<ControladorExtintor>();
            ext.EquiparExtintorConLitros(LitrosExtintor, CapacidadExtintor);
        }
        else if (ext != null && ext.TieneExtintor)
        {
            ext.Desposeer();
        }

        HerramientaContundente tubo = GetComponent<HerramientaContundente>();
        if (TieneTubo)
        {
            if (tubo == null) tubo = gameObject.AddComponent<HerramientaContundente>();
            if (!tubo.EstaPoseida) tubo.AdquirirTubo();
        }
        else if (tubo != null && tubo.EstaPoseida)
        {
            tubo.Desposeer();
        }

        IdentidadPersona id = GetComponent<IdentidadPersona>();
        if (id != null) id.TieneMochila = TieneMochila;
    }

    /// <summary>El jugador pierde todo (queda en su cuerpo).</summary>
    public void VaciarJugador()
    {
        TieneExtintor = false;
        LitrosExtintor = 0f;
        TieneTubo = false;
        Botiquines = 0;
        Comida = 0;
        TieneMochila = false;
        AplicarAHerramientas();
    }

    void Update()
    {
        if (!esJugador || Keyboard.current == null || Cursor.lockState != CursorLockMode.Locked) return;
        Keyboard k = Keyboard.current;
        if (k.hKey.wasPressedThisFrame || k.digit3Key.wasPressedThisFrame) UsarBotiquin();
        if (k.jKey.wasPressedThisFrame || k.digit4Key.wasPressedThisFrame) Comer();
    }

    public void UsarBotiquin()
    {
        SaludJugador salud = GetComponent<SaludJugador>();
        if (salud == null || !salud.EstaVivo) return;
        if (Botiquines <= 0)
        {
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion("No tienes botiquines. Búscalos en los cuerpos o en las aulas.", TipoIndicacion.Informativa, 2.5f);
            return;
        }
        if (salud.PorcentajeVida > 0.97f)
        {
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion("No estás herido.", TipoIndicacion.Informativa, 2f);
            return;
        }
        Botiquines--;
        salud.Curar(CuracionBotiquin);
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion("Usaste un botiquín (+50 de vida).", TipoIndicacion.MisionCumplida, 2.5f);
    }

    public void Comer()
    {
        SaludJugador salud = GetComponent<SaludJugador>();
        if (salud == null || !salud.EstaVivo) return;
        if (Comida <= 0)
        {
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion("No llevas comida ni agua.", TipoIndicacion.Informativa, 2f);
            return;
        }
        Comida--;
        salud.Curar(CuracionComida);
        ControladorPrimeraPersona fp = GetComponent<ControladorPrimeraPersona>();
        if (fp != null && fp.Estamina != null) fp.Estamina.Recuperar(EstaminaComida);
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion("Comiste algo: recuperas el aliento (+12 de vida, resistencia).", TipoIndicacion.MisionCumplida, 2.5f);
    }
}

/// <summary>
/// Cuerpo de una persona fallecida con lo que llevaba encima. [E] para tomar sus cosas.
/// </summary>
public class CuerpoSaqueable : MonoBehaviour, IInteractuable
{
    string nombre;
    readonly DatosInventario contenido = new DatosInventario();

    public static CuerpoSaqueable Crear(GameObject cuerpo, string nombrePersona, InventarioPersona origen)
    {
        CuerpoSaqueable c = cuerpo.GetComponent<CuerpoSaqueable>();
        if (c == null) c = cuerpo.AddComponent<CuerpoSaqueable>();
        c.nombre = nombrePersona;
        if (origen != null)
        {
            c.contenido.TieneExtintor = origen.TieneExtintor;
            c.contenido.LitrosExtintor = origen.LitrosExtintor;
            c.contenido.CapacidadExtintor = origen.CapacidadExtintor;
            c.contenido.TieneTubo = origen.TieneTubo;
            c.contenido.Botiquines = origen.Botiquines;
            c.contenido.Comida = origen.Comida;
            c.contenido.TieneMochila = origen.TieneMochila;
        }
        return c;
    }

    public string ObtenerTextoIndicacion(InteractorJugador interactor)
    {
        return contenido.Vacio
            ? $"{nombre} (sin pertenencias)"
            : $"[E] Revisar a {nombre}: {contenido.Resumen()}";
    }

    public bool PuedeInteractuar(InteractorJugador interactor)
    {
        return !contenido.Vacio;
    }

    public void Interactuar(InteractorJugador interactor)
    {
        InventarioPersona inv = interactor.GetComponent<InventarioPersona>();
        if (inv == null) inv = interactor.gameObject.AddComponent<InventarioPersona>();
        inv.SincronizarDesdeHerramientas();

        List<string> tomado = new List<string>();

        // Primero la mochila: así cabe todo lo demás.
        if (contenido.TieneMochila && !inv.TieneMochila)
        {
            inv.TieneMochila = true;
            contenido.TieneMochila = false;
            tomado.Add("su mochila (ahora cargas más)");
            PersonaAnimada p = PersonaAnimada.De(this);
            if (p != null) p.QuitarMochila();
        }
        int b = Mathf.Min(contenido.Botiquines, inv.Libre);
        if (b > 0)
        {
            inv.Botiquines += b;
            contenido.Botiquines -= b;
            tomado.Add(b == 1 ? "un botiquín" : $"{b} botiquines");
        }
        int c = Mathf.Min(contenido.Comida, inv.Libre);
        if (c > 0)
        {
            inv.Comida += c;
            contenido.Comida -= c;
            tomado.Add(c == 1 ? "algo de comida" : $"{c} raciones de comida");
        }
        if (contenido.TieneTubo && !inv.TieneTubo)
        {
            inv.TieneTubo = true;
            contenido.TieneTubo = false;
            tomado.Add("la barra de metal");
        }
        if (contenido.TieneExtintor && (!inv.TieneExtintor || contenido.LitrosExtintor > inv.LitrosExtintor + 0.2f))
        {
            // Intercambia: te llevas el más cargado y dejas el tuyo.
            bool dejas = inv.TieneExtintor;
            float tusLitros = inv.LitrosExtintor, tuCapacidad = inv.CapacidadExtintor;
            inv.TieneExtintor = true;
            inv.LitrosExtintor = contenido.LitrosExtintor;
            inv.CapacidadExtintor = contenido.CapacidadExtintor;
            contenido.TieneExtintor = dejas;
            contenido.LitrosExtintor = tusLitros;
            contenido.CapacidadExtintor = tuCapacidad;
            tomado.Add("el extintor");
        }
        inv.AplicarAHerramientas();

        string lleno = (contenido.Botiquines > 0 || contenido.Comida > 0) ? " No te cabe más: necesitas una mochila." : "";
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            (tomado.Count > 0 ? $"Tomaste de {nombre}: {string.Join(", ", tomado)}." : "No hay nada que te sirva.") + lleno,
            TipoIndicacion.Informativa, 3.5f);
    }
}

/// <summary>Contenido guardado en un cuerpo.</summary>
public class DatosInventario
{
    public bool TieneExtintor;
    public float LitrosExtintor;
    public float CapacidadExtintor = 6f;
    public bool TieneTubo;
    public int Botiquines;
    public int Comida;
    public bool TieneMochila;

    public bool Vacio => !TieneExtintor && !TieneTubo && Botiquines <= 0 && Comida <= 0 && !TieneMochila;

    public string Resumen()
    {
        return ResumenDe(TieneExtintor, LitrosExtintor, CapacidadExtintor, TieneTubo, Botiquines, Comida, TieneMochila);
    }

    public static string ResumenDe(bool extintor, float litros, float capacidad, bool tubo, int botiquines, int comida, bool mochila)
    {
        List<string> cosas = new List<string>();
        if (mochila) cosas.Add("mochila");
        if (extintor) cosas.Add($"extintor {Mathf.RoundToInt(litros / Mathf.Max(0.1f, capacidad) * 100f)}%");
        if (tubo) cosas.Add("barra de metal");
        if (botiquines > 0) cosas.Add(botiquines == 1 ? "botiquín" : $"{botiquines} botiquines");
        if (comida > 0) cosas.Add(comida == 1 ? "comida" : $"{comida} raciones de comida");
        return cosas.Count == 0 ? "nada" : string.Join(", ", cosas);
    }
}
