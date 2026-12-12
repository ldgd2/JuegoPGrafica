using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Habilidades que puede tener cada persona (determinan qué órdenes sabe cumplir).</summary>
[Flags]
public enum Habilidad
{
    Ninguna = 0,
    AbrirPuertas = 1,      // forzar cerraduras y puertas trabadas (puede hacerlo sola)
    Demolicion = 2,        // derribar escombros, paredes y obstáculos
    Herramientas = 4,      // usar la barra, el extintor y otras herramientas con eficacia
    PrimerosAuxilios = 8,  // curar heridos y al jugador
    Extincion = 16,        // apagar fuegos (incluso sin extintor, sofocándolos)
    Fuerza = 32,           // cargar objetos muy pesados y ayudar a empujar
}

/// <summary>
/// Identidad de una persona del simulacro (NPC o el personaje que controla el jugador):
/// nombre completo, fecha de nacimiento, rol y aspecto. Se usa en la pantalla de muerte
/// y en el memorial de víctimas al final.
/// </summary>
public class IdentidadPersona : MonoBehaviour
{
    public string Nombre;
    public string Rol = "Estudiante";
    [Tooltip("Puntos que otorga salvar a esta persona (Alumno 30, Limpieza 40, Téc. Lab 45, Docente/Admin 50, Seguridad 60, Decano 100).")]
    public int Puntos = 30;
    public DateTime Nacimiento;
    public bool EsMujer;
    public Color ColorRopa = Color.gray;
    public Color ColorPiel = new Color(0.78f, 0.6f, 0.45f);
    public Color ColorPelo = new Color(0.1f, 0.08f, 0.06f);
    public Habilidad Habilidades;

    [Header("Apariencia (modelo 3D)")]
    [Tooltip("Estatura en metros: el modelo se escala a esta altura.")]
    public float Estatura = 1.70f;
    [Tooltip("Conjunto de cada pieza: Casual, Suit, Punk, Formal… (ver PersonaAnimada).")]
    public string Cabeza = "", Torso = "", Piernas = "", Pies = "";
    public Color ColorPantalon = new Color(0.14f, 0.18f, 0.32f);
    public Color ColorZapatos = new Color(0.1f, 0.08f, 0.07f);
    [Tooltip("Lleva mochila: se ve en su espalda y le permite cargar más cosas.")]
    public bool TieneMochila;
    [Tooltip("Ruta en Resources de la textura recortada del rostro (ej. Personas/Decanocarapeinado).")]
    public string TexturaCara = "";
    /// <summary>Resistencia física al correr (1 = promedio; 0,6 se cansa enseguida, 1,4 aguanta mucho).</summary>
    public float Resistencia = 1f;

    [Header("Su historia")]
    public string Situacion;   // "Madre soltera", "Hijo único"…
    [TextArea] public string Vida;
    [TextArea] public string Deja;
    public int Huerfanos;

    public string TextoResistencia => Resistencia < 0.8f ? "se cansa rápido" : Resistencia > 1.2f ? "muy resistente" : "resistencia normal";

    public bool Tiene(Habilidad h) => (Habilidades & h) != 0;

    public static string NombreHabilidad(Habilidad h)
    {
        switch (h)
        {
            case Habilidad.AbrirPuertas: return "Abrir puertas";
            case Habilidad.Demolicion: return "Demolición";
            case Habilidad.Herramientas: return "Herramientas";
            case Habilidad.PrimerosAuxilios: return "Primeros auxilios";
            case Habilidad.Extincion: return "Extinción de fuego";
            case Habilidad.Fuerza: return "Fuerza";
        }
        return "";
    }

    public string TextoHabilidades()
    {
        List<string> l = new List<string>();
        foreach (Habilidad h in Enum.GetValues(typeof(Habilidad)))
        {
            if (h != Habilidad.Ninguna && Tiene(h)) l.Add(NombreHabilidad(h));
        }
        return l.Count == 0 ? "Sin habilidades especiales" : string.Join(" · ", l);
    }

    public int Edad
    {
        get
        {
            DateTime hoy = DateTime.Today;
            int edad = hoy.Year - Nacimiento.Year;
            if (Nacimiento.Date > hoy.AddYears(-edad)) edad--;
            return edad;
        }
    }

    public void CopiarDe(IdentidadPersona otra)
    {
        Nombre = otra.Nombre;
        Rol = otra.Rol;
        Puntos = otra.Puntos;
        Nacimiento = otra.Nacimiento;
        EsMujer = otra.EsMujer;
        ColorRopa = otra.ColorRopa;
        ColorPiel = otra.ColorPiel;
        ColorPelo = otra.ColorPelo;
        Habilidades = otra.Habilidades;
        Estatura = otra.Estatura;
        Cabeza = otra.Cabeza;
        Torso = otra.Torso;
        Piernas = otra.Piernas;
        Pies = otra.Pies;
        ColorPantalon = otra.ColorPantalon;
        ColorZapatos = otra.ColorZapatos;
        TieneMochila = otra.TieneMochila;
        TexturaCara = otra.TexturaCara;
        Resistencia = otra.Resistencia;
        Situacion = otra.Situacion;
        Vida = otra.Vida;
        Deja = otra.Deja;
        Huerfanos = otra.Huerfanos;
    }

    // ─────────────────────────────── Generación ───────────────────────────────

    static readonly string[] nombresMujer =
    {
        "Valeria", "Camila", "Daniela", "Mariana", "Gabriela", "Fernanda", "Andrea", "Lucía", "Paola", "Carla",
        "Natalia", "Sofía", "Ximena", "Alejandra", "Mónica", "Rocío", "Jimena", "Wara", "Kantuta", "Belén",
    };

    static readonly string[] nombresHombre =
    {
        "Diego", "Luis", "Carlos", "Mauricio", "Jorge", "Andrés", "Rodrigo", "Sergio", "Marcelo", "Óscar",
        "Gonzalo", "Javier", "Álvaro", "Ronald", "Fabián", "Miguel", "Iván", "Joaquín", "Erick", "Brayan",
    };

    static readonly string[] apellidos =
    {
        "Mamani", "Quispe", "Flores", "Rojas", "Gutiérrez", "Vargas", "Justiniano", "Suárez", "Áñez", "Rivero",
        "Montero", "Peña", "Chávez", "Salvatierra", "Roca", "Zambrana", "Arteaga", "Cuéllar", "Paz", "Saucedo",
        "Choque", "Condori", "Ortiz", "Melgar", "Parada", "Terrazas", "Vaca", "Aguilera", "Ribera", "Méndez",
    };

    static readonly HashSet<string> usados = new HashSet<string>();

    public static void ReiniciarNombres()
    {
        usados.Clear();
    }

    /// <summary>Agrega (o completa) una identidad aleatoria a 'go'.</summary>
    public static IdentidadPersona Asignar(GameObject go, string rol, Color ropa, int? mujer = null)
    {
        IdentidadPersona id = go.GetComponent<IdentidadPersona>();
        if (id == null) id = go.AddComponent<IdentidadPersona>();

        id.EsMujer = mujer.HasValue ? mujer.Value == 1 : UnityEngine.Random.value < 0.5f;
        id.Rol = rol;
        id.ColorRopa = ropa;

        string nombre = "";
        for (int intento = 0; intento < 30; intento++)
        {
            string pila = id.EsMujer
                ? nombresMujer[UnityEngine.Random.Range(0, nombresMujer.Length)]
                : nombresHombre[UnityEngine.Random.Range(0, nombresHombre.Length)];
            string ap1 = apellidos[UnityEngine.Random.Range(0, apellidos.Length)];
            string ap2 = apellidos[UnityEngine.Random.Range(0, apellidos.Length)];
            if (ap2 == ap1) continue;
            nombre = $"{pila} {ap1} {ap2}";
            if (usados.Add(nombre)) break;
        }
        bool docente = rol.StartsWith("Docente");
        bool administrativo = rol.StartsWith("Administrativo");
        bool limpieza = rol.Contains("Limpieza");
        bool tecnico = rol.StartsWith("Técnico");
        bool seguridad = rol.StartsWith("Seguridad");
        bool adulto = docente || administrativo || limpieza || tecnico || seguridad;

        id.Puntos = seguridad ? 60
                  : (docente || administrativo) ? 50
                  : tecnico ? 45
                  : limpieza ? 40
                  : 30;

        id.Nombre = docente ? "Ing. " + nombre : nombre;

        DateTime hoy = DateTime.Today;
        int edad = adulto ? UnityEngine.Random.Range(32, 58) : UnityEngine.Random.Range(18, 27);
        id.Nacimiento = hoy.AddYears(-edad).AddDays(-UnityEngine.Random.Range(1, 364));

        Color[] pieles =
        {
            new Color(0.87f, 0.70f, 0.55f), new Color(0.76f, 0.57f, 0.42f),
            new Color(0.64f, 0.45f, 0.32f), new Color(0.52f, 0.36f, 0.25f),
        };
        id.ColorPiel = pieles[UnityEngine.Random.Range(0, pieles.Length)];
        Color[] pelos =
        {
            new Color(0.06f, 0.05f, 0.05f), new Color(0.16f, 0.1f, 0.06f), new Color(0.3f, 0.2f, 0.12f),
            adulto ? new Color(0.55f, 0.55f, 0.55f) : new Color(0.1f, 0.07f, 0.05f),
        };
        id.ColorPelo = pelos[UnityEngine.Random.Range(0, pelos.Length)];

        // Estatura variada (distribución aproximadamente normal) y ropa combinando piezas.
        float media = id.EsMujer ? 1.58f : 1.70f;
        float desvio = id.EsMujer ? 0.06f : 0.07f;
        float n = (UnityEngine.Random.value + UnityEngine.Random.value + UnityEngine.Random.value - 1.5f) * 2f; // ~[-3,3]
        id.Estatura = Mathf.Clamp(media + n * desvio, id.EsMujer ? 1.45f : 1.55f, id.EsMujer ? 1.80f : 1.95f);
        PersonaAnimada.ElegirRopa(id, docente || administrativo);
        if (docente)
        {
            Color[] trajesDocente =
            {
                new Color(0.11f, 0.13f, 0.20f), new Color(0.16f, 0.16f, 0.19f),
                new Color(0.22f, 0.14f, 0.15f), new Color(0.14f, 0.18f, 0.16f),
            };
            id.ColorRopa = trajesDocente[UnityEngine.Random.Range(0, trajesDocente.Length)];
        }
        else if (administrativo)
        {
            Color[] trajesAdmin =
            {
                new Color(0.26f, 0.34f, 0.44f), new Color(0.38f, 0.34f, 0.29f),
                new Color(0.24f, 0.32f, 0.32f), new Color(0.32f, 0.28f, 0.36f),
            };
            id.ColorRopa = trajesAdmin[UnityEngine.Random.Range(0, trajesAdmin.Length)];
        }
        else if (limpieza)
        {
            id.Torso = "Worker";
            id.Piernas = "Worker";
            id.Pies = "Worker";
            id.Cabeza = id.EsMujer ? "Casual" : "Casual2";
            id.ColorRopa = new Color(0.16f, 0.54f, 0.48f);
            id.ColorPantalon = new Color(0.14f, 0.22f, 0.36f);
        }
        else if (seguridad)
        {
            id.Torso = id.EsMujer ? "Formal" : "Worker";
            id.Piernas = id.EsMujer ? "Formal" : "Suit";
            id.Pies = id.Piernas;
            id.Cabeza = id.EsMujer ? "Formal" : "Suit";
            id.ColorRopa = new Color(0.07f, 0.10f, 0.20f);
            id.ColorPantalon = new Color(0.06f, 0.07f, 0.10f);
        }
        else if (tecnico)
        {
            id.Torso = id.EsMujer ? "Formal" : "Adventurer";
            id.Piernas = id.EsMujer ? "Casual" : "Casual2";
            id.Pies = id.Piernas;
            id.Cabeza = id.EsMujer ? "Casual" : "Casual2";
            id.ColorRopa = new Color(0.88f, 0.91f, 0.95f);
            id.ColorPantalon = new Color(0.16f, 0.19f, 0.24f);
        }
        id.TieneMochila = UnityEngine.Random.value < (adulto ? 0.12f : 0.45f);

        // Resistencia al correr: cada persona distinta (los mayores, en promedio, menos).
        float rn = (UnityEngine.Random.value + UnityEngine.Random.value + UnityEngine.Random.value - 1.5f) * 2f; // ~[-3,3]
        id.Resistencia = Mathf.Clamp(1f + rn * 0.2f - (edad > 40 ? (edad - 40) * 0.012f : 0f), 0.55f, 1.5f);

        // Su vida: a quién cuida, qué estaba por hacer, a quién deja atrás.
        HistoriasPersonas.Asignar(id);

        // Habilidades: 1 o 2 al azar según el rol.
        Habilidad[] todas = { Habilidad.AbrirPuertas, Habilidad.Demolicion, Habilidad.Herramientas,
                              Habilidad.PrimerosAuxilios, Habilidad.Extincion, Habilidad.Fuerza };
        if (seguridad)
            id.Habilidades = Habilidad.Fuerza | Habilidad.Extincion | Habilidad.PrimerosAuxilios;
        else if (tecnico)
            id.Habilidades = Habilidad.Herramientas | Habilidad.AbrirPuertas;
        else if (limpieza)
            id.Habilidades = Habilidad.AbrirPuertas | Habilidad.Fuerza;
        else
            id.Habilidades = (docente || administrativo) ? Habilidad.PrimerosAuxilios : Habilidad.Ninguna;

        int cantidad = UnityEngine.Random.value < 0.45f ? 2 : 1;
        for (int i = 0; i < cantidad; i++)
        {
            id.Habilidades |= todas[UnityEngine.Random.Range(0, todas.Length)];
        }
        return id;
    }

    /// <summary>Asigna la identidad especial del Decano de la FICCT.</summary>
    public static IdentidadPersona AsignarDecano(GameObject go, string nombreDecano = "Decano")
    {
        IdentidadPersona id = go.GetComponent<IdentidadPersona>();
        if (id == null) id = go.AddComponent<IdentidadPersona>();

        id.EsMujer = false;
        id.Nombre = nombreDecano;
        id.Rol = "Decano de la FICCT";
        id.Puntos = 100;
        id.ColorRopa = new Color(0.10f, 0.14f, 0.24f);
        id.ColorPiel = new Color(0.76f, 0.57f, 0.42f);
        id.ColorPelo = new Color(0.58f, 0.58f, 0.60f);
        id.ColorPantalon = new Color(0.08f, 0.09f, 0.12f);
        id.ColorZapatos = new Color(0.05f, 0.04f, 0.04f);
        id.Estatura = 1.75f;
        id.Cabeza = "Suit";
        id.Torso = "Suit";
        id.Piernas = "Suit";
        id.Pies = "Suit";
        id.TieneMochila = false;
        id.TexturaCara = "Personas/Decanocarapeinado";
        id.Resistencia = 0.85f;

        DateTime hoy = DateTime.Today;
        id.Nacimiento = hoy.AddYears(-56).AddDays(-45);

        id.Situacion = "Decano de la Facultad";
        id.Vida = "Decano de la FICCT. Se quedó en su oficina del Decanato revisando actas antes de la emergencia.";
        id.Deja = "Toda la facultad —docentes, administrativos y estudiantes— lo esperaba en el punto de encuentro.";
        id.Huerfanos = 0;
        id.Habilidades = Habilidad.PrimerosAuxilios | Habilidad.AbrirPuertas;
        return id;
    }

    // ─────────────────────────────── Formato ───────────────────────────────

    static readonly string[] meses = { "ENE", "FEB", "MAR", "ABR", "MAY", "JUN", "JUL", "AGO", "SEP", "OCT", "NOV", "DIC" };

    public static string Fecha(DateTime f)
    {
        return $"{f.Day:00} {meses[f.Month - 1]} {f.Year}";
    }

    public static string Causa(TipoDano causa)
    {
        switch (causa)
        {
            case TipoDano.Humo: return "Intoxicación por humo";
            case TipoDano.Asfixia: return "Asfixia";
            case TipoDano.Fuego: return "Quemaduras";
            case TipoDano.Derrumbe: return "Aplastamiento por derrumbe";
            case TipoDano.Contundente: return "Traumatismo craneal";
            case TipoDano.Electrico: return "Electrocución";
            case TipoDano.Pisoteo: return "Aplastado por la multitud";
            case TipoDano.Infarto: return "Paro cardíaco";
            case TipoDano.Caida: return "Caída desde altura";
            default: return "Hemorragia";
        }
    }
}

/// <summary>Una víctima del accidente.</summary>
public class Baja
{
    public string Nombre;
    public string Rol;
    public DateTime Nacimiento;
    public DateTime Fallecimiento;
    public string Causa;
    public TipoDano TipoCausa;    // para recrear su muerte con la animación correcta
    public bool EsMujer;
    public Color ColorRopa, ColorPiel, ColorPelo;
    public bool ControladaPorJugador;
    public float Estatura = 1.7f;
    public string Cabeza, Torso, Piernas, Pies;
    public Color ColorPantalon, ColorZapatos;
    public bool TieneMochila;
    public Vector3 Posicion;      // dónde murió (para la cámara de muertes)
    public float Orientacion;     // hacia dónde miraba (grados)
    public GameObject Cuerpo;     // su cuerpo, si sigue en la escena
    public float AlturaCaida;     // si murió por una caída: desde cuántos metros
    public bool MatadoPorJugador; // lo mataste tú
    public string Arma;           // "tubo", "extintor"… (si lo mató alguien)
    public Vector3 PosicionAtacante;
    public Baja Asesino;          // aspecto de quien lo mató (para recrearlo)
    public string Situacion, Vida, Deja;   // su historia
    public int Huerfanos;
}

/// <summary>
/// Lleva la cuenta de quienes murieron en el accidente (no se muestra durante el juego;
/// se revela al final en el memorial de la pantalla de resultados).
/// </summary>
public static class RegistroBajas
{
    static readonly List<Baja> bajas = new List<Baja>();

    public static IReadOnlyList<Baja> Bajas => bajas;
    public static int Cantidad => bajas.Count;

    public static void Limpiar()
    {
        bajas.Clear();
    }

    /// <summary>Con qué lo mataste (o null si no fuiste tú).</summary>
    public static string ArmaDe(InfoDano info)
    {
        GameObject o = info.Origen;
        if (o == null || o.GetComponentInParent<SaludJugador>() == null) return null;
        if (o.GetComponent<ControladorExtintor>() != null && info.Tipo == TipoDano.Asfixia) return "extintor";
        if (o.GetComponent<HerramientaContundente>() != null) return "tubo";
        return "golpe";
    }

    /// <summary>Completa la baja con lo que se sabe del último golpe: altura de la caída y si lo mató el jugador.</summary>
    public static void Completar(Baja b, InfoDano info)
    {
        if (b == null) return;
        b.AlturaCaida = info.AlturaCaida;
        if (b.ControladaPorJugador) return;
        string arma = ArmaDe(info);
        if (arma == null) return;
        SaludJugador sj = info.Origen.GetComponentInParent<SaludJugador>();
        b.MatadoPorJugador = true;
        b.Arma = arma;
        b.PosicionAtacante = sj.transform.position;
        IdentidadPersona quien = sj.GetComponent<IdentidadPersona>();
        if (quien != null) b.Asesino = Crear(quien, TipoDano.Generico, true);
        b.Causa = arma == "extintor" ? "Asfixia por el CO₂ del extintor — lo mataste tú"
                : arma == "tubo" ? "Golpe en la cabeza con un tubo de acero — lo mataste tú"
                : "Traumatismo por golpes — lo mataste tú";
    }

    public static Baja Registrar(IdentidadPersona id, TipoDano causa, bool jugador)
    {
        Baja b = Crear(id, causa, jugador);
        if (b != null) bajas.Add(b);
        return b;
    }

    static Baja Crear(IdentidadPersona id, TipoDano causa, bool jugador)
    {
        if (id == null) return null;
        Baja b = new Baja
        {
            Nombre = id.Nombre,
            Rol = id.Rol,
            Nacimiento = id.Nacimiento,
            Fallecimiento = DateTime.Today,
            Causa = IdentidadPersona.Causa(causa),
            TipoCausa = causa,
            EsMujer = id.EsMujer,
            ColorRopa = id.ColorRopa,
            ColorPiel = id.ColorPiel,
            ColorPelo = id.ColorPelo,
            ControladaPorJugador = jugador,
            Estatura = id.Estatura,
            Cabeza = id.Cabeza,
            Torso = id.Torso,
            Piernas = id.Piernas,
            Pies = id.Pies,
            ColorPantalon = id.ColorPantalon,
            ColorZapatos = id.ColorZapatos,
            TieneMochila = id.TieneMochila,
            Posicion = id.transform.position,
            Orientacion = id.transform.eulerAngles.y,
            Cuerpo = jugador ? null : id.gameObject,
            Situacion = id.Situacion,
            Vida = id.Vida,
            Deja = id.Deja,
            Huerfanos = id.Huerfanos,
        };
        return b;
    }
}
