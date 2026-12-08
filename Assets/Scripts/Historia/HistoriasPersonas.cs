using System;
using System.Collections.Generic;
using Random = UnityEngine.Random;

/// <summary>
/// Cada persona del edificio tiene una vida: quién es, a quién cuida, qué estaba por hacer.
/// Si muere, la tarjeta de la cámara de muertes dice a quién deja atrás.
/// Las historias se eligen según su edad, si es docente o estudiante y si es hombre o mujer.
/// </summary>
public static class HistoriasPersonas
{
    /// <summary>Lo que se arma para una persona.</summary>
    public struct Resultado
    {
        public string Situacion;  // rótulo corto: "Madre soltera", "Hijo único"…
        public string Vida;       // quién era
        public string Deja;       // a quién deja atrás si muere
        public int Huerfanos;     // menores que se quedan sin padre o madre
    }

    // ─────────────────────────────── Datos para rellenar ───────────────────────────────

    static readonly string[] ninos = { "Mateo", "Santiago", "Thiago", "Benjamín", "Joaquín", "Gael", "Lucas", "Dylan", "Emiliano", "Tadeo", "Bruno", "Iker" };
    static readonly string[] ninas = { "Sofía", "Valentina", "Isabella", "Emma", "Luciana", "Antonella", "Renata", "Abigail", "Mía", "Camila", "Julieta", "Zoe" };
    static readonly string[] adultosH = { "Rodrigo", "Marcelo", "Jorge", "Ricardo", "Fernando", "Óscar", "Ramiro", "Gustavo", "Wilson", "Edwin" };
    static readonly string[] adultasM = { "Patricia", "Roxana", "Silvia", "Carmen", "Mónica", "Ximena", "Lorena", "Gladys", "Verónica", "Rosario" };
    static readonly string[] pueblos = { "Montero", "Warnes", "San Julián", "Camiri", "Vallegrande", "Concepción", "San Ignacio de Velasco", "Yapacaní", "Portachuelo", "Roboré", "Comarapa", "Samaipata" };
    static readonly string[] ciudades = { "Riberalta", "Trinidad", "Cobija", "Tarija", "Sucre", "Potosí", "Oruro", "Cochabamba", "Puerto Suárez", "Guayaramerín" };
    static readonly string[] paises = { "Brasil", "Perú", "Paraguay", "Venezuela", "Colombia", "Ecuador" };
    static readonly string[] perros = { "Firulais", "Toby", "Canela", "Rocky", "Luna", "Negro", "Pelusa", "Max" };

    static T De<T>(T[] a) => a[Random.Range(0, a.Length)];
    static string NombreHijo(bool nina) => nina ? De(ninas) : De(ninos);

    /// <summary>Una plantilla de vida, válida para un rango de edad y tipo de persona.</summary>
    class Plantilla
    {
        public int EdadMin, EdadMax;
        public bool? Docente;     // null = cualquiera
        public bool? Mujer;       // null = cualquiera
        public float Peso = 1f;
        public Func<Ctx, Resultado> Armar;
    }

    /// <summary>Lo que la plantilla sabe de la persona (para conjugar en masculino/femenino).</summary>
    class Ctx
    {
        public bool Mujer;
        public int Edad;
        public string Pila;   // nombre de pila
        public string G(string masc, string fem) => Mujer ? fem : masc;
        public string o => Mujer ? "a" : "o";            // solo → sola
        public string el => Mujer ? "ella" : "él";
        public string Hijo => Mujer ? "Hija" : "Hijo";
        public string Padre => Mujer ? "madre" : "padre";
    }

    static string Lista(List<string> l)
    {
        if (l.Count == 1) return l[0];
        return string.Join(", ", l.GetRange(0, l.Count - 1)) + " y " + l[l.Count - 1];
    }

    /// <summary>Hijos con nombres y edades (mayor primero).</summary>
    static List<(string nombre, int edad, bool nina)> Hijos(int n, int edadMin, int edadMax)
    {
        var l = new List<(string, int, bool)>();
        HashSet<string> usados = new HashSet<string>();
        for (int i = 0; i < n; i++)
        {
            bool nina = Random.value < 0.5f;
            string nom = NombreHijo(nina);
            for (int k = 0; k < 6 && !usados.Add(nom); k++) nom = NombreHijo(nina);
            l.Add((nom, Random.Range(edadMin, edadMax + 1), nina));
        }
        l.Sort((a, b) => b.Item2.CompareTo(a.Item2));
        return l;
    }

    static string Describir(List<(string nombre, int edad, bool nina)> hijos)
    {
        List<string> partes = new List<string>();
        foreach (var h in hijos) partes.Add($"{h.nombre} ({h.edad})");
        return Lista(partes);
    }

    static int Menores(List<(string nombre, int edad, bool nina)> hijos)
    {
        int n = 0;
        foreach (var h in hijos) if (h.edad < 18) n++;
        return n;
    }

    // ─────────────────────────────── Las historias ───────────────────────────────

    static readonly List<Plantilla> plantillas = new List<Plantilla>
    {
        // ══════════ ESTUDIANTES ══════════
        new Plantilla { EdadMin = 19, EdadMax = 26, Docente = false, Peso = 1.2f, Armar = c =>
        {
            int edadHijo = Random.Range(1, Math.Max(2, c.Edad - 18));
            bool nina = Random.value < 0.5f;
            string hijo = NombreHijo(nina);
            return new Resultado
            {
                Situacion = c.G("Padre soltero", "Madre soltera"),
                Vida = $"{c.G("Padre soltero", "Madre soltera")} desde los {c.Edad - edadHijo}. Estudiaba de día y vendía salteñas de noche para criar a {hijo}, de {edadHijo} años. Llevaba su foto en la funda del celular.",
                Deja = $"{hijo}, de {edadHijo} años, queda con su abuela. Todavía pregunta cuándo vuelve {c.G("papá", "mamá")}.",
                Huerfanos = 1,
            };
        }},
        new Plantilla { EdadMin = 18, EdadMax = 26, Docente = false, Peso = 1.3f, Armar = c =>
        {
            string pueblo = De(pueblos);
            int anio = DateTime.Today.Year + Random.Range(1, 4);
            return new Resultado
            {
                Situacion = $"Primer{(c.Mujer ? "a" : "o")} universitari{c.o} de su familia",
                Vida = $"{c.G("El primero", "La primera")} de su familia en pisar una universidad. Sus padres, agricultores de {pueblo}, vendieron dos vacas para pagar su matrícula.",
                Deja = $"Sus padres soñaban con verl{c.o} con el título en {anio}. En {pueblo} ya le decían «{c.G("el ingeniero", "la ingeniera")}».",
            };
        }},
        new Plantilla { EdadMin = 18, EdadMax = 26, Docente = false, Armar = c => new Resultado
        {
            Situacion = $"{c.Hijo} únic{c.o}",
            Vida = $"{c.Hijo} únic{c.o}. Su madre, viuda, limpia oficinas de noche para pagarle la carrera.",
            Deja = $"Su madre queda sola en el mundo. {c.G("Él", "Ella")} era todo lo que le quedaba.",
        }},
        new Plantilla { EdadMin = 19, EdadMax = 26, Docente = false, Peso = 0.9f, Armar = c =>
        {
            int n = Random.Range(2, 5);
            var hermanos = Hijos(n, 6, Math.Max(7, c.Edad - 4));
            return new Resultado
            {
                Situacion = "Cría a sus hermanos",
                Vida = $"Perdió a sus padres en un accidente a los 16 y desde entonces cría {(c.Mujer ? "sola" : "solo")} a sus {n} hermanos menores: {Describir(hermanos)}.",
                Deja = $"{Lista(hermanos.ConvertAll(h => h.nombre))} quedan huérfanos por segunda vez.",
                Huerfanos = Menores(hermanos),
            };
        }},
        new Plantilla { EdadMin = 22, EdadMax = 26, Docente = false, Armar = c => new Resultado
        {
            Situacion = "A punto de graduarse",
            Vida = $"Defendía su tesis el mes que viene, después de seis años de carrera. Su familia ya había alquilado el salón para la fiesta.",
            Deja = "La tesis quedó en su laptop, terminada. Le faltaba solo la defensa.",
        }},
        new Plantilla { EdadMin = 20, EdadMax = 26, Docente = false, Mujer = false, Peso = 0.9f, Armar = c =>
        {
            int meses = Random.Range(2, 8);
            bool nina = Random.value < 0.5f;
            string bebe = NombreHijo(nina);
            string pareja = De(adultasM);
            return new Resultado
            {
                Situacion = "Iba a ser padre",
                Vida = $"Su pareja, {pareja}, está embarazada de {meses} meses. Ya habían elegido el nombre: {bebe}. Trabajaba los fines de semana para comprar la cuna.",
                Deja = $"{bebe} nacerá sin conocer a su padre.",
                Huerfanos = 1,
            };
        }},
        new Plantilla { EdadMin = 20, EdadMax = 26, Docente = false, Mujer = true, Peso = 0.7f, Armar = c =>
        {
            int meses = Random.Range(3, 8);
            return new Resultado
            {
                Situacion = "Embarazada",
                Vida = $"Embarazada de {meses} meses. Pensaba congelar el semestre recién cuando naciera el bebé.",
                Deja = "Su pareja perdió a las dos personas que más quería el mismo día.",
            };
        }},
        new Plantilla { EdadMin = 18, EdadMax = 25, Docente = false, Armar = c => new Resultado
        {
            Situacion = "Becad" + c.o + " de provincia",
            Vida = $"Becad{c.o}, llegó de {De(ciudades)} hace dos años. Comparte cuarto con tres compañeros y llama a su abuela todos los domingos.",
            Deja = "Este domingo su abuela esperará la llamada junto al teléfono.",
        }},
        new Plantilla { EdadMin = 19, EdadMax = 26, Docente = false, Armar = c => new Resultado
        {
            Situacion = "Sostén de su madre enferma",
            Vida = $"Trabaja de noche como repartidor{(c.Mujer ? "a" : "")} en moto para pagar las sesiones de diálisis de su madre, tres veces por semana.",
            Deja = "Nadie más puede pagar el tratamiento de su madre.",
        }},
        new Plantilla { EdadMin = 21, EdadMax = 26, Docente = false, Peso = 0.8f, Armar = c =>
        {
            string pareja = c.Mujer ? De(adultosH) : De(adultasM);
            int meses = Random.Range(2, 11);
            return new Resultado
            {
                Situacion = $"Recién casad{c.o}",
                Vida = $"Se casó con {pareja} hace {meses} meses. Vivían en un cuarto alquilado y ahorraban para un terreno.",
                Deja = $"{pareja} queda {(c.Mujer ? "viudo" : "viuda")} con apenas {c.Edad + Random.Range(-1, 3)} años.",
            };
        }},
        new Plantilla { EdadMin = 18, EdadMax = 24, Docente = false, Peso = 0.7f, Armar = c => new Resultado
        {
            Situacion = "Deportista",
            Vida = $"Jugaba en la selección de fútbol de la universidad. El sábado tenían la final.",
            Deja = "Su equipo jugará la final con su camiseta colgada en el banco.",
        }},
        new Plantilla { EdadMin = 18, EdadMax = 26, Docente = false, Peso = 0.7f, Armar = c => new Resultado
        {
            Situacion = "Músic" + c.o,
            Vida = $"Tocaba el charango en una peña los viernes y soñaba con grabar su primer disco.",
            Deja = "Su madre guarda el último audio que le mandó: una canción a medio componer.",
        }},
        new Plantilla { EdadMin = 18, EdadMax = 26, Docente = false, Armar = c =>
        {
            bool nina = Random.value < 0.5f;
            string hermano = NombreHijo(nina);
            int edad = Random.Range(7, 13);
            return new Resultado
            {
                Situacion = $"Herman{c.o} mayor",
                Vida = $"Herman{c.o} mayor. {hermano}, de {edad} años, quiere ser ingenier{(nina ? "a" : "o")} «como {c.el}» y l{c.o} espera cada tarde para hacer la tarea.",
                Deja = $"{hermano} sigue guardándole un lugar en la mesa.",
            };
        }},
        new Plantilla { EdadMin = 19, EdadMax = 26, Docente = false, Peso = 0.6f, Armar = c => new Resultado
        {
            Situacion = "Creció en un hogar de niños",
            Vida = $"Creció en un hogar de niños. Hace tres meses encontró a su madre biológica y almorzaban juntos los domingos: ella le cocinaba majadito.",
            Deja = "Tuvieron solo tres meses juntos.",
        }},
        new Plantilla { EdadMin = 18, EdadMax = 26, Docente = false, Peso = 0.6f, Armar = c =>
        {
            string perro = De(perros);
            return new Resultado
            {
                Situacion = $"Vive sol{c.o}",
                Vida = $"Vive sol{c.o} con su perro {perro} en un cuarto alquilado cerca del Plan 3000. Le daba la mitad de su almuerzo.",
                Deja = $"{perro} sigue esperando echado en la puerta del cuarto.",
            };
        }},
        new Plantilla { EdadMin = 19, EdadMax = 26, Docente = false, Peso = 0.6f, Armar = c =>
        {
            string pais = De(paises);
            return new Resultado
            {
                Situacion = $"Estudiante extranjer{c.o}",
                Vida = $"Llegó de {pais} con una mochila y una beca. Mandaba la mitad de lo que ganaba a su familia.",
                Deja = $"En {pais}, su familia tardará días en enterarse. Su madre todavía no tiene pasaporte para venir a buscarl{c.o}.",
            };
        }},

        // ══════════ DOCENTES ══════════
        new Plantilla { EdadMin = 38, EdadMax = 52, Docente = true, Peso = 1.2f, Armar = c =>
        {
            int n = Random.Range(2, 4);
            var hijos = Hijos(n, 4, 16);
            return new Resultado
            {
                Situacion = c.G("Padre soltero", "Madre soltera"),
                Vida = $"{c.G("Padre soltero", "Madre soltera")} de {n} hijos: {Describir(hijos)}. Corrige exámenes de madrugada para poder ir a sus actos escolares.",
                Deja = $"Deja huérfanos a {Lista(hijos.ConvertAll(h => h.nombre))}.",
                Huerfanos = Menores(hijos),
            };
        }},
        new Plantilla { EdadMin = 40, EdadMax = 58, Docente = true, Armar = c =>
        {
            var hijo = Hijos(1, 9, 17)[0];
            int anios = Random.Range(3, 9);
            return new Resultado
            {
                Situacion = c.G("Viudo", "Viuda"),
                Vida = $"Enviudó hace {anios} años y crió {(c.Mujer ? "sola" : "solo")} a {hijo.nombre}, que hoy tiene {hijo.edad}. Le enseñó a programar en la mesa de la cocina.",
                Deja = $"{hijo.nombre}, de {hijo.edad} años, se queda sin padre ni madre.",
                Huerfanos = 1,
            };
        }},
        new Plantilla { EdadMin = 38, EdadMax = 60, Docente = true, Peso = 1.4f, Armar = c =>
        {
            int n = Random.Range(1, 4);
            var hijos = Hijos(n, 3, Math.Min(25, c.Edad - 22));
            string pareja = c.Mujer ? De(adultosH) : De(adultasM);
            int anios = Math.Max(5, c.Edad - Random.Range(26, 32));
            return new Resultado
            {
                Situacion = c.G("Padre de familia", "Madre de familia"),
                Vida = $"{(c.Mujer ? "Casada" : "Casado")} con {pareja} desde hace {anios} años. {(n == 1 ? "Su hijo" : "Sus hijos")}: {Describir(hijos)}. Los domingos hacía churrasco en el patio.",
                Deja = $"{pareja} y {(n == 1 ? hijos[0].nombre : "sus " + n + " hijos")} l{c.o} esperaban para cenar esa noche.",
                Huerfanos = Menores(hijos),
            };
        }},
        new Plantilla { EdadMin = 55, EdadMax = 60, Docente = true, Peso = 1.3f, Armar = c =>
        {
            int meses = Random.Range(2, 9);
            return new Resultado
            {
                Situacion = "A punto de jubilarse",
                Vida = $"Le faltaban {meses} meses para jubilarse tras {c.Edad - 28} años de docencia. Ya tenía pasajes para conocer el mar con su {(c.Mujer ? "esposo" : "esposa")}.",
                Deja = "Los pasajes siguen en el cajón de su escritorio.",
            };
        }},
        new Plantilla { EdadMin = 50, EdadMax = 60, Docente = true, Armar = c =>
        {
            int n = Random.Range(2, 6);
            return new Resultado
            {
                Situacion = c.G("Abuelo", "Abuela"),
                Vida = $"{c.G("Abuelo", "Abuela")} de {n} nietos. Los viernes los recogía del colegio y los llevaba por helado.",
                Deja = "Este viernes nadie irá a recoger a sus nietos.",
            };
        }},
        new Plantilla { EdadMin = 40, EdadMax = 60, Docente = true, Armar = c => new Resultado
        {
            Situacion = "Cuida a su madre",
            Vida = $"Cuida a su madre, que tiene alzhéimer. Cada noche le recordaba quién era y le cantaba la misma canción.",
            Deja = $"Su madre seguirá preguntando por {c.el}, sin entender por qué ya no llega.",
        }},
        new Plantilla { EdadMin = 40, EdadMax = 58, Docente = true, Peso = 0.8f, Armar = c =>
        {
            var hijo = Hijos(1, 10, 24)[0];
            return new Resultado
            {
                Situacion = $"{c.G("Padre", "Madre")} de un hijo con discapacidad",
                Vida = $"{c.G("Padre", "Madre")} de {hijo.nombre}, de {hijo.edad} años, que tiene síndrome de Down. Su mayor miedo era qué pasaría con {(hijo.nina ? "ella" : "él")} cuando ya no estuviera.",
                Deja = $"Ese miedo se volvió real: {hijo.nombre} queda sin quien l{(hijo.nina ? "a" : "o")} cuide.",
                Huerfanos = 1,
            };
        }},
        new Plantilla { EdadMin = 45, EdadMax = 60, Docente = true, Armar = c => new Resultado
        {
            Situacion = "Maestr" + c.o + " de generaciones",
            Vida = $"Formó a más de {Random.Range(8, 25) * 100} ingenieros. Se sabía el nombre de cada alumno y prestaba plata a los que no tenían para el micro.",
            Deja = "Cientos de exalumnos llenarán el velorio. Ninguno olvidará su primera clase.",
        }},
        new Plantilla { EdadMin = 42, EdadMax = 52, Docente = true, Peso = 0.8f, Armar = c =>
        {
            var hijo = Hijos(1, 1, 4)[0];
            return new Resultado
            {
                Situacion = $"{c.G("Padre", "Madre")} después de años de intentarlo",
                Vida = $"Tras ocho años de tratamientos, fue {c.Padre} a los {c.Edad - hijo.edad}. {hijo.nombre} tiene {hijo.edad} {(hijo.edad == 1 ? "año" : "años")} y recién aprendió a decir «{c.G("papá", "mamá")}».",
                Deja = $"{hijo.nombre} no se acordará de su {c.Padre}.",
                Huerfanos = 1,
            };
        }},
        new Plantilla { EdadMin = 42, EdadMax = 60, Docente = true, Armar = c =>
        {
            bool nina = Random.value < 0.6f;
            string hijo = NombreHijo(nina);
            return new Resultado
            {
                Situacion = c.G("Divorciado", "Divorciada"),
                Vida = $"Divorciad{c.o}, pasó años sin hablarse con su {(nina ? "hija" : "hijo")} {hijo}. Hace un mes se reconciliaron.",
                Deja = $"{hijo} había prometido visitarl{c.o} el domingo. Llegó tarde por un mes.",
            };
        }},
        new Plantilla { EdadMin = 38, EdadMax = 60, Docente = true, Peso = 0.6f, Armar = c => new Resultado
        {
            Situacion = "Sobreviviente de cáncer",
            Vida = $"Venció un cáncer hace dos años. Decía que cada clase era un regalo que no pensaba desperdiciar.",
            Deja = "Su familia había festejado el alta definitiva el mes pasado.",
        }},
    };

    // ─────────────────────────────── Elegir ───────────────────────────────

    public static Resultado Generar(bool mujer, int edad, bool docente, string nombre)
    {
        Ctx c = new Ctx { Mujer = mujer, Edad = edad, Pila = nombre };
        List<Plantilla> validas = new List<Plantilla>();
        float total = 0f;
        foreach (Plantilla p in plantillas)
        {
            if (edad < p.EdadMin || edad > p.EdadMax) continue;
            if (p.Docente.HasValue && p.Docente.Value != docente) continue;
            if (p.Mujer.HasValue && p.Mujer.Value != mujer) continue;
            validas.Add(p);
            total += p.Peso;
        }
        if (validas.Count == 0)
        {
            return new Resultado
            {
                Situacion = mujer ? "Hija y hermana" : "Hijo y hermano",
                Vida = "Tenía planes para el fin de semana.",
                Deja = "Su familia todavía no sabe que no volverá.",
            };
        }
        float r = Random.value * total;
        foreach (Plantilla p in validas)
        {
            r -= p.Peso;
            if (r <= 0f) return p.Armar(c);
        }
        return validas[validas.Count - 1].Armar(c);
    }

    public static void Asignar(IdentidadPersona id)
    {
        if (id == null) return;
        bool docente = id.Rol != null && id.Rol.StartsWith("Docente");
        Resultado r = Generar(id.EsMujer, id.Edad, docente, id.Nombre);
        id.Situacion = r.Situacion;
        id.Vida = r.Vida;
        id.Deja = r.Deja;
        id.Huerfanos = r.Huerfanos;
    }
}
