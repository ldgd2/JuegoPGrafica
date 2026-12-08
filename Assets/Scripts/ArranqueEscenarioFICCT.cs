using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Arranque automático del escenario FICCT. Se ejecuta en cada carga de escena (también al reiniciar
/// el simulacro) y garantiza, sin tocar la escena a mano, que:
/// - El edificio FICCT_Edificio tenga colisiones, luces, puertas, vidrios, extintores, etc.
///   (<see cref="ConfiguradorColisionesFICCT"/>).
/// - Todas las puertas abribles se puedan derribar (<see cref="PuertaRompible"/>).
/// - El jugador pueda agarrar y lanzar objetos (<see cref="ManipuladorObjetosFisicos"/>).
/// - El edificio tenga eventos dinámicos de emergencia (<see cref="EventosDinamicosEmergencia"/>).
/// - <see cref="LimiteEscenario"/> cubra el edificio completo (4 pisos + patio).
/// </summary>
public static class ArranqueEscenarioFICCT
{
    const string NombreEdificio = "FICCT_Edificio";
    const string NombreLosaReferencia = "P1_Losa_PlantaBaja";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Registrar()
    {
        SceneManager.sceneLoaded -= AlCargarEscena;
        SceneManager.sceneLoaded += AlCargarEscena;
    }

    static void AlCargarEscena(Scene escena, LoadSceneMode modo)
    {
        GameObject edificio = BuscarEdificio();
        GestorEmergencia.SuprimirInicioAutomatico = false;
        if (edificio == null)
        {
            return;
        }

        // Nueva partida: se reinicia la lista de víctimas y los nombres usados.
        RegistroBajas.Limpiar();
        IdentidadPersona.ReiniciarNombres();
        Time.timeScale = 1f;
        Time.fixedDeltaTime = 0.02f;

        // 0) Conversión Blender → Unity (se calcula antes de que nada se mueva).
        CoordenadasFICCT.Inicializar(edificio);

        // 1) Colisiones y ensamblado completo del modelo (si no lo hizo ya un componente de la escena).
        if (edificio.GetComponent<ConfiguradorColisionesFICCT>() == null)
        {
            edificio.AddComponent<ConfiguradorColisionesFICCT>(); // Su Awake ensambla todo.
        }

        // 0) Hora al azar: mañana, tarde, atardecer o noche (antes de que el humo guarde la niebla y el ambiente).
        if (CoordenadasFICCT.Listo) HoraDelDia.Aplicar();

        // 1a) Ventanas nuevas en los muros exteriores (antes de partir el edificio en bloques).
        if (CoordenadasFICCT.Listo && edificio.transform.Find("Ventanas_Extra") == null)
        {
            Debug.Log($"FICCT: {VentanasExtra.Abrir(edificio)} ventanas nuevas hacia afuera.");
        }

        // 1b) Edificio 100% destructible: fractura muros/losas en bloques y crea la fachada exterior.
        if (CoordenadasFICCT.Listo && edificio.GetComponent<EdificioDestructible>() == null)
        {
            edificio.AddComponent<EdificioDestructible>().Inicializar(edificio);
        }

        // 1c) Escaleras seguras: barandas altas invisibles y bordes del hueco cerrados (nadie se cae al saltar).
        if (CoordenadasFICCT.Listo && edificio.transform.Find("Barandas_Seguridad") == null)
        {
            int barandas = BarandasSeguridadFICCT.Construir(edificio);
            Debug.Log($"FICCT: {barandas} barreras de seguridad en las escaleras.");
        }

        // 2) Puertas derribables a golpes o lanzando objetos.
        foreach (PuertaCortafuego puerta in edificio.GetComponentsInChildren<PuertaCortafuego>(true))
        {
            if (puerta.GetComponent<PuertaRompible>() == null)
            {
                puerta.gameObject.AddComponent<PuertaRompible>();
            }
        }

        // 3) Eventos dinámicos (lámparas, techo, derrumbe, ventanas, chispazos y objetos sueltos).
        EventosDinamicosEmergencia eventos = edificio.GetComponent<EventosDinamicosEmergencia>();
        if (eventos == null)
        {
            eventos = edificio.AddComponent<EventosDinamicosEmergencia>();
        }

        // 3a) Interior de facultad: cielo raso, lámparas, carteles, estantes, cafetería, detectores de humo…
        if (GameObject.Find("Ambientacion_FICCT") == null && AmbientacionFICCT.Construir(edificio))
        {
            List<Vector3> detectores = new List<Vector3>();
            List<int> pisos = new List<int>();
            foreach (DetectorAmb d in AmbientacionFICCT.Datos.detectores)
            {
                detectores.Add(AmbientacionFICCT.P(d.p));
                pisos.Add(d.piso);
            }
            SistemaFuego.Instancia.RegistrarDetectores(detectores, pisos);
        }

        // 3b) Muebles sueltos con física (pupitres, sillas, mesas) y comida/botiquines encima.
        if (GameObject.Find("Mobiliario_Fisico") == null)
        {
            MobiliarioFisico.Preparar(edificio);
            int provisiones = ProvisionesFICCT.Colocar(new GameObject("Provisiones").transform);
            Debug.Log($"FICCT: {provisiones} provisiones repartidas.");
        }

        // 3b2) Ningún borde sin pared: ventanales en el perímetro y barandas en los huecos interiores.
        if (CoordenadasFICCT.Listo && edificio.transform.Find("Cerramiento_Bordes") == null)
        {
            Debug.Log($"FICCT: {CerramientoBordes.Cerrar(edificio)} bordes abiertos cerrados.");
        }
        // 3b3) El campus alrededor (lo que se ve por las ventanas).
        EntornoCampus.Construir();

        // 3c) Humo que se propaga por pasillos, aulas y escaleras (calcula muros y puertas una vez).
        SistemaHumo.Instancia.Inicializar();

        // 4) Jugador: agarrar/lanzar objetos.
        ControladorPrimeraPersona jugador = Object.FindAnyObjectByType<ControladorPrimeraPersona>();
        if (jugador != null && jugador.GetComponent<ManipuladorObjetosFisicos>() == null)
        {
            jugador.gameObject.AddComponent<ManipuladorObjetosFisicos>();
        }
        if (jugador != null && jugador.GetComponent<SistemaRelevoJugador>() == null)
        {
            jugador.gameObject.AddComponent<SistemaRelevoJugador>(); // muerte en cámara lenta y relevo de personaje
        }
        if (jugador != null && jugador.GetComponent<ComandanteNPC>() == null)
        {
            jugador.gameObject.AddComponent<ComandanteNPC>(); // dar órdenes a otras personas
        }
        if (jugador != null && jugador.GetComponent<HUDSupervivencia>() == null)
        {
            jugador.gameObject.AddComponent<HUDSupervivencia>(); // HUD nuevo (vida, inventario, acciones, F1)
        }

        // 5) Modo historia: llegas al parcial del 4.º piso y en medio ocurre la catástrofe.
        if (jugador != null && CoordenadasFICCT.Listo && Object.FindAnyObjectByType<DirectorHistoriaFICCT>() == null)
        {
            GestorEmergencia.SuprimirInicioAutomatico = true; // la emergencia la dispara la historia
            eventos.HabilitarDerrumbeGrande = false;         // la historia tiene su propio derrumbe
            GameObject director = new GameObject("DirectorHistoriaFICCT");
            director.AddComponent<DirectorHistoriaFICCT>().Inicializar(edificio);
        }

        // 5b) Poca vida: blanco y negro salvo el rojo, y aturdimiento al azar.
        if (jugador != null && jugador.GetComponent<EfectoSaludBaja>() == null) jugador.gameObject.AddComponent<EfectoSaludBaja>();

        // 5c) Linternas: de noche hay varias; de día solo en lugares oscuros.
        if (jugador != null && jugador.GetComponent<LinternaJugador>() == null)
        {
            jugador.gameObject.AddComponent<LinternaJugador>();
            Debug.Log($"FICCT: {LinternaItem.Repartir(jugador.transform)} linternas repartidas ({HoraDelDia.Momento}).");
        }

        // 6) La gente te sigue, te avisa cuando se muere y la ves morir.
        if (jugador != null) TestigosEmergencia.Preparar(jugador.transform);

        // 7) Solo se dibuja lo que se puede ver (tu piso y los vecinos); todo lo demás sigue funcionando.
        CullingPorPisos.Preparar();
    }

    static GameObject BuscarEdificio()
    {
        GameObject edificio = GameObject.Find(NombreEdificio);
        if (edificio != null)
        {
            return edificio;
        }

        GameObject losa = GameObject.Find(NombreLosaReferencia);
        return losa != null ? losa.transform.root.gameObject : null;
    }
}
