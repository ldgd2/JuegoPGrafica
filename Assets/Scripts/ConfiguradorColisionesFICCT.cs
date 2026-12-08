using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Ensamblador automático del modelo 3D FICCT_Edificio.
/// Al arrastrar FICCT_Edificio.fbx a la escena y añadirle este script (o ejecutar su menú contextual),
/// configura automáticamente en los 4 pisos:
/// - Colisiones estáticas (MeshCollider) en pisos, paredes, escaleras, mobiliario y patio.
/// - Luces reales (Point Light) en cada Luminaria_Normal_* y Luz_Emergencia_*, vinculadas a <see cref="LucesAlarma"/>.
/// - Puertas que se abren/cierran (<see cref="PuertaCortafuego"/>) en Puerta_Abrible_*.
/// - Puertas trabadas (<see cref="PuertaAtascada"/>) vinculadas a su cristal rompible (<see cref="VidrioPuertaAtascada"/>).
/// - Ventanas rompibles (<see cref="VentanaRompible"/>) en Ventana_Rompible_*.
/// - Extintores con niveles variados de combustible utilizable (<see cref="ExtintorItem"/>) en Extintor_*.
/// - Tubos metálicos arrancables con fuerza (<see cref="TuboArrancable"/>) en Tubo_Arrancable_*.
/// - Pulsadores de alarma (<see cref="PulsadorAlarma"/>), barricadas (<see cref="ObstaculoDestructible"/>) y señales (<see cref="ControladorSenalSalida"/>).
/// </summary>
public class ConfiguradorColisionesFICCT : MonoBehaviour
{
    [Header("Ensamblado Automático del Edificio FICCT")]
    [SerializeField] bool ensamblarAlIniciar = true;
    [SerializeField] float intensidadLucesNormales = 2.2f;
    [SerializeField] float rangoLucesNormales = 15.5f;
    [SerializeField] float intensidadLucesEmergencia = 3.5f;
    [SerializeField] float rangoLucesEmergencia = 14.0f;

    [Header("Modelo antiguo superpuesto")]
    [Tooltip("building_00X es un modelo viejo del edificio superpuesto al FICCT: tiene losas a 1.3 m del piso real " +
             "que actúan como paredes invisibles (ej. en las escaleras). Se oculta y no tiene colisión.")]
    [SerializeField] bool ocultarModeloAntiguo = true;

    bool ensambladoEnEjecucion;

    void Awake()
    {
        if (ensamblarAlIniciar && !ensambladoEnEjecucion)
        {
            EnsamblarEdificioCompleto();
        }
    }

    [ContextMenu("Generar MeshColliders en Hijos")]
    public void GenerarColisionesEnHijos()
    {
        EnsamblarEdificioCompleto();
    }

    [ContextMenu("Ensamblar Todo el Edificio FICCT (Luces, Puertas, Vidrios, Extintores, Tubos)")]
    public void EnsamblarEdificioCompleto()
    {
        ensambladoEnEjecucion = true;

        // La raíz del modelo no tiene malla: un collider ahí solo estorba.
        if (GetComponent<MeshFilter>() == null)
        {
            foreach (Collider c in GetComponents<Collider>())
            {
                c.enabled = false; if (Application.isPlaying) Destroy(c); else DestroyImmediate(c);
            }
        }

        MeshFilter[] mallas = GetComponentsInChildren<MeshFilter>(includeInactive: true);
        List<Light> lucesNormalesCreadas = new List<Light>();
        List<Light> lucesEmergenciaCreadas = new List<Light>();
        List<Renderer> panelesLuminariasNormales = new List<Renderer>();

        Dictionary<string, PuertaAtascada> puertasAtascadas = new Dictionary<string, PuertaAtascada>();
        Dictionary<string, VidrioPuertaAtascada> vidriosPuertas = new Dictionary<string, VidrioPuertaAtascada>();

        // Niveles realistas de combustible (en fracción 0..1 sobre tanque de 6.0 L) para variar entre pisos
        float[] nivelesCombustibleVariados = { 1.00f, 0.70f, 0.85f, 0.55f, 0.90f, 0.40f, 0.75f, 0.35f, 1.00f };
        int indiceExtintor = 0;
        int indicePuertaAbrible = 0;
        int colisionadoresReemplazados = 0;

        for (int i = 0; i < mallas.Length; i++)
        {
            MeshFilter mf = mallas[i];
            if (mf == null || mf.sharedMesh == null)
            {
                continue;
            }

            GameObject go = mf.gameObject;
            string n = go.name;

            // 0. MODELO ANTIGUO SUPERPUESTO (building_004): sin colisión y oculto.
            if (n.StartsWith("building_"))
            {
                foreach (Collider c in go.GetComponents<Collider>())
                {
                    // Destroy recién actúa al final del cuadro: se apaga YA para que los rayos de la fachada
                    // nueva (mismo cuadro) no lo tomen por una pared que en el juego no existe.
                    c.enabled = false;
                    c.enabled = false; if (Application.isPlaying) Destroy(c); else DestroyImmediate(c);
                }
                Renderer rAntiguo = go.GetComponent<Renderer>();
                if (rAntiguo != null && ocultarModeloAntiguo) rAntiguo.enabled = false;
                continue;
            }

            // BoxColliders de 1x1x1 por defecto agregados a mano: no coinciden con la malla, se descartan.
            QuitarBoxColliderPorDefecto(go);

            // 1. LUMINARIAS NORMALES POR PISO
            if (n.StartsWith("Luminaria_Normal_"))
            {
                Light luz = AsegurarLuzHija(
                    go.transform,
                    "LuzPuntual_Normal",
                    new Vector3(0f, -0.28f, 0f),
                    new Color(1.0f, 0.96f, 0.88f),
                    intensidadLucesNormales,
                    rangoLucesNormales,
                    encendidaInicial: true);
                lucesNormalesCreadas.Add(luz);

                Renderer rend = go.GetComponent<Renderer>();
                if (rend != null) panelesLuminariasNormales.Add(rend);
                continue;
            }

            // 2. LUCES DE EMERGENCIA POR PISO
            if (n.StartsWith("Luz_Emergencia_"))
            {
                Light luz = AsegurarLuzHija(
                    go.transform,
                    "LuzPuntual_Emergencia",
                    new Vector3(0f, -0.22f, 0f),
                    new Color(1.0f, 0.18f, 0.08f),
                    intensidadLucesEmergencia,
                    rangoLucesEmergencia,
                    encendidaInicial: false);
                lucesEmergenciaCreadas.Add(luz);
                continue;
            }

            // 3. SEÑALES DE SALIDA (SHADER GRAPH)
            if (n.StartsWith("Senal_") || n.StartsWith("Cartel_"))
            {
                if (go.GetComponent<ControladorSenalSalida>() == null)
                {
                    go.AddComponent<ControladorSenalSalida>();
                }
                continue;
            }

            // 4. PUERTAS ABRIBLES CON PIVOTE EN LA BISAGRA
            if (n.StartsWith("Puerta_Abrible_"))
            {
                AsegurarBoxColliderAjustado(go, mf.sharedMesh, margenExtra: 0.02f);
                PuertaCortafuego puerta = go.GetComponent<PuertaCortafuego>();
                if (puerta == null)
                {
                    puerta = go.AddComponent<PuertaCortafuego>();
                    // Alternamos puertas abiertas (para tránsito inicial de NPCs y misión de cerrarlas) y cerradas
                    bool empiezaAbierta = n.Contains("EscaleraEmerg") || n.Contains("LabComputo_Norte") || (indicePuertaAbrible % 2 == 0);
                    puerta.ConfigurarInicial(abiertaAlInicio: empiezaAbierta, angAbierta: 92f, angCerrada: 0f, criticaHumo: empiezaAbierta);
                }
                indicePuertaAbrible++;
                continue;
            }

            // 5. PUERTAS ATASCADAS (NO ABREN CON E, TIENEN VIDRIO ROMPIBLE)
            if (n.StartsWith("Puerta_Atascada_"))
            {
                Collider col = AsegurarBoxColliderAjustado(go, mf.sharedMesh, margenExtra: 0.02f);
                AsegurarNavMeshObstacleCarve(go, mf.sharedMesh);

                PuertaAtascada atascada = go.GetComponent<PuertaAtascada>();
                if (atascada == null)
                {
                    atascada = go.AddComponent<PuertaAtascada>();
                }

                string clave = n.Substring("Puerta_Atascada_".Length);
                puertasAtascadas[clave] = atascada;
                continue;
            }

            // 6. PANEL DE VIDRIO DE PUERTA ATASCADA (ROMPIBLE CON TUBO)
            if (n.StartsWith("Vidrio_PuertaAtascada_"))
            {
                AsegurarBoxColliderAjustado(go, mf.sharedMesh, margenExtra: 0.04f);
                VidrioPuertaAtascada vidrio = go.GetComponent<VidrioPuertaAtascada>();
                if (vidrio == null)
                {
                    vidrio = go.AddComponent<VidrioPuertaAtascada>();
                }

                string clave = n.Substring("Vidrio_PuertaAtascada_".Length);
                vidriosPuertas[clave] = vidrio;
                continue;
            }

            // 7. VENTANAS INDIVIDUALES ROMPIBLES
            if (n.StartsWith("Ventana_Rompible_"))
            {
                AsegurarBoxColliderAjustado(go, mf.sharedMesh, margenExtra: 0.04f);
                if (go.GetComponent<VentanaRompible>() == null)
                {
                    go.AddComponent<VentanaRompible>();
                }
                continue;
            }

            // 8. EXTINTORES CON NIVELES DE COMBUSTIBLE UTILIZABLE
            if (n.StartsWith("Extintor_"))
            {
                AsegurarBoxColliderAjustado(go, mf.sharedMesh, margenExtra: 0.12f);
                ExtintorItem ext = go.GetComponent<ExtintorItem>();
                if (ext == null)
                {
                    ext = go.AddComponent<ExtintorItem>();
                    float pct = nivelesCombustibleVariados[indiceExtintor % nivelesCombustibleVariados.Length];
                    if (n.Contains("Lleno")) pct = 1.0f;
                    else if (n.Contains("Medio")) pct = 0.55f;
                    ext.ConfigurarNivelCombustible(capacidadLitros: 6.0f, porcentajeInicial: pct);
                }
                indiceExtintor++;
                continue;
            }

            // 9. TUBOS METÁLICOS ARRANCABLES CON FUERZA
            if (n.StartsWith("Tubo_Arrancable_"))
            {
                AsegurarBoxColliderAjustado(go, mf.sharedMesh, margenExtra: 0.12f);
                if (go.GetComponent<TuboArrancable>() == null)
                {
                    go.AddComponent<TuboArrancable>();
                }
                continue;
            }

            // 10. PULSADORES MANUALES DE ALARMA
            if (n.StartsWith("Pulsador_Alarma_"))
            {
                AsegurarBoxColliderAjustado(go, mf.sharedMesh, margenExtra: 0.12f);
                if (go.GetComponent<PulsadorAlarma>() == null)
                {
                    go.AddComponent<PulsadorAlarma>();
                }
                continue;
            }

            // 11. BARRICADAS Y ESCOMBROS DESTRUCTIBLES CON EL TUBO
            if (n.StartsWith("Obstaculo_Destructible_"))
            {
                AsegurarBoxColliderAjustado(go, mf.sharedMesh, margenExtra: 0.05f);
                AsegurarNavMeshObstacleCarve(go, mf.sharedMesh);
                if (go.GetComponent<ObstaculoDestructible>() == null)
                {
                    go.AddComponent<ObstaculoDestructible>();
                }
                continue;
            }

            // 12. ESTRUCTURA ESTÁTICA (PISOS, MUROS, ESCALERAS, MOBILIARIO, PATIO)
            // Los BoxCollider/Capsule agregados a mano envuelven TODO el objeto (ej. el muro perimetral
            // se vuelve una caja de 94×152×3.2 m que tapa el patio). La estructura usa siempre su malla exacta.
            MeshCollider mc = null;
            foreach (Collider c in go.GetComponents<Collider>())
            {
                if (c is MeshCollider existenteMalla && !existenteMalla.convex && mc == null)
                {
                    mc = existenteMalla;
                    continue;
                }
                c.enabled = false; if (Application.isPlaying) Destroy(c); else DestroyImmediate(c);
                colisionadoresReemplazados++;
            }
            if (mc == null)
            {
                mc = go.AddComponent<MeshCollider>();
            }
            mc.convex = false;
            mc.sharedMesh = mf.sharedMesh;
        }

        if (colisionadoresReemplazados > 0)
        {
            Debug.Log($"FICCT: se reemplazaron {colisionadoresReemplazados} colliders agregados a mano por MeshColliders exactos.");
        }

        // Vincula cada PuertaAtascada con su respectivo VidrioPuertaAtascada
        foreach (var par in puertasAtascadas)
        {
            if (vidriosPuertas.TryGetValue(par.Key, out VidrioPuertaAtascada vidrio))
            {
                par.Value.VincularVidrio(vidrio);
            }
        }

        // Conecta automáticamente todas las luces de los 4 pisos con LucesAlarma
        if (lucesNormalesCreadas.Count > 0 || lucesEmergenciaCreadas.Count > 0)
        {
            LucesAlarma gestorLuces = FindAnyObjectByType<LucesAlarma>();
            if (gestorLuces == null)
            {
                gestorLuces = gameObject.AddComponent<LucesAlarma>();
            }

            gestorLuces.RegistrarLucesAdicionales(
                lucesEmergenciaCreadas,
                lucesNormalesCreadas,
                panelesLuminariasNormales);
        }

        Debug.Log($"FICCT Ensamblado: {lucesNormalesCreadas.Count} luces normales, {lucesEmergenciaCreadas.Count} luces de emergencia, " +
                  $"{indicePuertaAbrible} puertas abribles, {puertasAtascadas.Count} puertas atascadas con vidrio, {indiceExtintor} extintores.");
    }

    bool TieneColliderValido(GameObject go)
    {
        foreach (Collider c in go.GetComponents<Collider>())
        {
            if (c is BoxCollider b && b.size == Vector3.one && b.center == Vector3.zero) continue;
            return true;
        }
        return false;
    }

    void QuitarBoxColliderPorDefecto(GameObject go)
    {
        foreach (BoxCollider box in go.GetComponents<BoxCollider>())
        {
            if (box.size == Vector3.one && box.center == Vector3.zero)
            {
                if (Application.isPlaying) Destroy(box); else DestroyImmediate(box);
            }
        }
    }

    Collider AsegurarBoxColliderAjustado(GameObject go, Mesh malla, float margenExtra)
    {
        Collider existente = null;
        foreach (Collider c in go.GetComponents<Collider>())
        {
            if (c is BoxCollider bc && bc.size == Vector3.one && bc.center == Vector3.zero) continue; // descartado
            existente = c;
            break;
        }
        if (existente != null && !(existente is MeshCollider))
        {
            return existente;
        }

        if (existente is MeshCollider mcPrevio)
        {
            if (Application.isPlaying) Destroy(mcPrevio);
            else DestroyImmediate(mcPrevio);
        }

        BoxCollider box = go.AddComponent<BoxCollider>();
        Bounds b = malla.bounds;
        box.center = b.center;
        box.size = new Vector3(
            Mathf.Max(0.08f, b.size.x + margenExtra),
            Mathf.Max(0.08f, b.size.y + margenExtra),
            Mathf.Max(0.08f, b.size.z + margenExtra));
        return box;
    }

    void AsegurarNavMeshObstacleCarve(GameObject go, Mesh malla)
    {
        NavMeshObstacle obs = go.GetComponent<NavMeshObstacle>();
        if (obs == null)
        {
            obs = go.AddComponent<NavMeshObstacle>();
        }

        Bounds b = malla.bounds;
        obs.shape = NavMeshObstacleShape.Box;
        obs.center = b.center;
        obs.size = new Vector3(Mathf.Max(0.2f, b.size.x), Mathf.Max(0.5f, b.size.y), Mathf.Max(0.2f, b.size.z));
        obs.carving = true;
        obs.carveOnlyStationary = false;
    }

    Light AsegurarLuzHija(
        Transform padre,
        string nombreLuz,
        Vector3 offsetLocal,
        Color colorLuz,
        float intensidad,
        float rango,
        bool encendidaInicial)
    {
        Transform existente = padre.Find(nombreLuz);
        Light luz;
        if (existente != null)
        {
            luz = existente.GetComponent<Light>();
            if (luz == null) luz = existente.gameObject.AddComponent<Light>();
        }
        else
        {
            GameObject luzObj = new GameObject(nombreLuz);
            luzObj.transform.SetParent(padre, false);
            luzObj.transform.localPosition = offsetLocal;
            luz = luzObj.AddComponent<Light>();
        }

        luz.type = LightType.Point;
        luz.color = colorLuz;
        luz.intensity = intensidad;
        luz.range = rango;
        luz.shadows = LightShadows.None; // Óptimo para 70+ luces distribuidas en 4 pisos
        luz.enabled = encendidaInicial;
        return luz;
    }
}
