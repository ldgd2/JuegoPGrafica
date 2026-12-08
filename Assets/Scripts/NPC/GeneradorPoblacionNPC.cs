using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Generador modular para poblar fácilmente los 4 pisos, aulas y laboratorio de la FICCT
/// con las 20+ personas requeridas (evacuadores variados, personas desorientadas y heridos atrapados)
/// reutilizando el prefab base de Persona sin tener que configurar uno por uno manualmente.
/// </summary>
public class GeneradorPoblacionNPC : MonoBehaviour
{
    [Header("Prefab Base y Destinos")]
    [Tooltip("Puedes arrastrar Assets/Prefabs/Persona.prefab aquí.")]
    [SerializeField] GameObject prefabPersonaBase;
    [SerializeField] Transform puntoEncuentroPatio;
    [SerializeField] Transform[] puntosAulasYPasillos;
    [SerializeField] Transform[] salidasDelEdificio;
    [SerializeField] Transform[] ubicacionesHeridosAtrapados;

    [Header("Cantidades a Generar")]
    [SerializeField] bool generarAlIniciar = true;
    [SerializeField] int cantidadEvacuadoresNormales = 20;
    [SerializeField] int cantidadDesorientados = 2;
    [SerializeField] int cantidadHeridosAtrapados = 3;

    [Header("Diferenciación Visual Opcional")]
    [SerializeField] Color colorDesorientado = new Color(0.95f, 0.78f, 0.18f);
    [SerializeField] Color colorHerido = new Color(0.92f, 0.25f, 0.25f);

    readonly List<NPCBase> generados = new List<NPCBase>();

    void Awake()
    {
        if (generarAlIniciar && prefabPersonaBase != null)
        {
            GenerarPoblacion();
        }
    }

    public void GenerarPoblacion()
    {
        if (prefabPersonaBase == null)
        {
            Debug.LogWarning("GeneradorPoblacionNPC: Asigna prefabPersonaBase (ej. Persona.prefab) en el Inspector.");
            return;
        }

        for (int i = 0; i < cantidadEvacuadoresNormales; i++)
        {
            Vector3 pos = ObtenerPosicionAparicion(puntosAulasYPasillos, i);
            GameObject instancia = CrearInstanciaEnNavMesh(pos, $"NPC_Evacuador_{i + 1:00}");
            NPCEvacuador npc = AsegurarTipoPolimorfico<NPCEvacuador>(instancia);
            npc.AsignarConfiguracion(puntoEncuentroPatio, puntosAulasYPasillos, salidasDelEdificio);
            generados.Add(npc);
        }

        for (int i = 0; i < cantidadDesorientados; i++)
        {
            Vector3 pos = ObtenerPosicionAparicion(puntosAulasYPasillos, cantidadEvacuadoresNormales + i);
            GameObject instancia = CrearInstanciaEnNavMesh(pos, $"NPC_Desorientado_{i + 1:00}");
            NPCDesorientado npc = AsegurarTipoPolimorfico<NPCDesorientado>(instancia);
            npc.AsignarConfiguracion(puntoEncuentroPatio, puntosAulasYPasillos, salidasDelEdificio);
            TintarInstancia(instancia, colorDesorientado);
            generados.Add(npc);
        }

        Transform[] origenHeridos = (ubicacionesHeridosAtrapados != null && ubicacionesHeridosAtrapados.Length > 0)
            ? ubicacionesHeridosAtrapados
            : puntosAulasYPasillos;

        for (int i = 0; i < cantidadHeridosAtrapados; i++)
        {
            Vector3 pos = ObtenerPosicionAparicion(origenHeridos, i);
            GameObject instancia = CrearInstanciaEnNavMesh(pos, $"NPC_HeridoAtrapado_{i + 1:00}");
            NPCAtrapadoHerido npc = AsegurarTipoPolimorfico<NPCAtrapadoHerido>(instancia);
            npc.AsignarConfiguracion(puntoEncuentroPatio, null, salidasDelEdificio);
            TintarInstancia(instancia, colorHerido);
            generados.Add(npc);
        }
    }

    Vector3 ObtenerPosicionAparicion(Transform[] puntos, int indice)
    {
        Vector3 basePos = transform.position;
        if (puntos != null && puntos.Length > 0)
        {
            Transform t = puntos[indice % puntos.Length];
            if (t != null)
            {
                Vector2 dispersion = Random.insideUnitCircle * 1.4f;
                basePos = t.position + new Vector3(dispersion.x, 0f, dispersion.y);
            }
        }
        else
        {
            Vector2 dispersion = Random.insideUnitCircle * 8f;
            basePos = transform.position + new Vector3(dispersion.x, 0f, dispersion.y);
        }

        if (NavMesh.SamplePosition(basePos, out NavMeshHit hit, 4f, NavMesh.AllAreas))
        {
            return hit.position;
        }
        return basePos;
    }

    GameObject CrearInstanciaEnNavMesh(Vector3 posicion, string nombre)
    {
        GameObject obj = Instantiate(prefabPersonaBase, posicion, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), transform);
        obj.name = nombre;

        // Asegura collider para que InteractorJugador pueda detectarlo con Raycast [E].
        if (obj.GetComponentInChildren<Collider>() == null)
        {
            CapsuleCollider col = obj.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.9f, 0f);
            col.radius = 0.35f;
            col.height = 1.8f;
        }

        // Persona 3D (hombre o mujer, ropa y estatura al azar) en lugar de la cápsula.
        if (obj.GetComponent<IdentidadPersona>() == null && PersonaAnimada.Disponible)
        {
            Color[] ropa = { new Color(0.25f, 0.45f, 0.85f), new Color(0.2f, 0.65f, 0.45f), new Color(0.55f, 0.35f, 0.7f),
                             new Color(0.85f, 0.5f, 0.3f), new Color(0.75f, 0.75f, 0.8f), new Color(0.7f, 0.2f, 0.2f) };
            IdentidadPersona id = IdentidadPersona.Asignar(obj, "Estudiante de la FICCT", ropa[Random.Range(0, ropa.Length)]);
            FiguraPersona.VestirNPC(obj, id);
        }

        return obj;
    }

    T AsegurarTipoPolimorfico<T>(GameObject obj) where T : NPCBase
    {
        T existente = obj.GetComponent<T>();
        if (existente != null && existente.GetType() == typeof(T))
        {
            return existente;
        }

        // Si el prefab traía PersonaEvacuando y queremos convertirlo en NPCDesorientado o NPCAtrapadoHerido,
        // copiamos la referencia visual del cuerpo antes de reemplazar el componente.
        Transform cuerpoHijo = obj.transform.childCount > 0 ? obj.transform.GetChild(0) : null;
        NPCBase previo = obj.GetComponent<NPCBase>();
        if (previo != null)
        {
            DestroyImmediate(previo);
        }

        T nuevo = obj.AddComponent<T>();
        MotorMovimientoNavMesh motor = obj.GetComponent<MotorMovimientoNavMesh>();
        if (motor != null && cuerpoHijo != null)
        {
            motor.InicializarCuerpoVisual(cuerpoHijo, PersonaAnimada.De(obj.transform) != null ? 0f : 0.12f, 3f);
        }
        return nuevo;
    }

    void TintarInstancia(GameObject obj, Color color)
    {
        Renderer rend = obj.GetComponentInChildren<Renderer>();
        if (rend != null)
        {
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            rend.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", color);
            mpb.SetColor("_Color", color);
            rend.SetPropertyBlock(mpb);
        }
    }
}
