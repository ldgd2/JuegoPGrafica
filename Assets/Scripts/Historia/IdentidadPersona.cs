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
        id.Nombre = docente ? (id.EsMujer ? "Ing. " : "Ing. ") + nombre : nombre;

        DateTime hoy = DateTime.Today;
        int edad = docente ? UnityEngine.Random.Range(38, 61) : UnityEngine.Random.Range(18, 27);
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
            docente ? new Color(0.55f, 0.55f, 0.55f) : new Color(0.1f, 0.07f, 0.05f),
        };
        id.ColorPelo = pelos[UnityEngine.Random.Range(0, pelos.Length)];

        // Estatura variada (distribución aproximadamente normal) y ropa combinando piezas.
        float media = id.EsMujer ? 1.58f : 1.70f;
        float desvio = id.EsMujer ? 0.06f : 0.07f;
        float n = (UnityEngine.Random.value + UnityEngine.Random.value + UnityEngine.Random.value - 1.5f) * 2f; // ~[-3,3]
        id.Estatura = Mathf.Clamp(media + n * desvio, id.EsMujer ? 1.45f : 1.55f, id.EsMujer ? 1.80f : 1.95f);
        PersonaAnimada.ElegirRopa(id, docente);
        id.TieneMochila = UnityEngine.Random.value < (docente ? 0.15f : 0.45f);

        // Habilidades: 1 o 2 al azar (el docente siempre sabe primeros auxilios).
        Habilidad[] todas = { Habilidad.AbrirPuertas, Habilidad.Demolicion, Habilidad.Herramientas,
                              Habilidad.PrimerosAuxilios, Habilidad.Extincion, Habilidad.Fuerza };
        id.Habilidades = docente ? Habilidad.PrimerosAuxilios : Habilidad.Ninguna;
        int cantidad = UnityEngine.Random.value < 0.45f ? 2 : 1;
        for (int i = 0; i < cantidad; i++)
        {
            id.Habilidades |= todas[UnityEngine.Random.Range(0, todas.Length)];
        }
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
            case TipoDano.Contundente: return "Traumatismo";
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

    public static Baja Registrar(IdentidadPersona id, TipoDano causa, bool jugador)
    {
        if (id == null) return null;
        Baja b = new Baja
        {
            Nombre = id.Nombre,
            Rol = id.Rol,
            Nacimiento = id.Nacimiento,
            Fallecimiento = DateTime.Today,
            Causa = IdentidadPersona.Causa(causa),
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
        };
        bajas.Add(b);
        return b;
    }
}
