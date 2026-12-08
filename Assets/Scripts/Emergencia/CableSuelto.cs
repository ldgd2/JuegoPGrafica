using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Un cable pelado que quedó colgando tras la explosión o el cortocircuito: chisporrotea, ilumina en azul
/// a destellos y electrocuta a quien pase muy cerca (jugador o personas).
/// </summary>
public class CableSuelto : MonoBehaviour
{
    public float Radio = 1.3f;
    public float DanoPorSegundo = 38f;

    ParticleSystem chispas;
    Light luz;
    AudioSource audioFuente;
    float proximaChispa, relojDano;
    SaludJugador jugador;
    static readonly Collider[] cerca = new Collider[32];

    public static CableSuelto Crear(Vector3 cerca)
    {
        Vector3 p = cerca;
        if (Physics.Raycast(cerca + Vector3.up * 0.3f, Vector3.down, out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore)) p = hit.point;
        GameObject go = new GameObject("Cable_Suelto");
        go.transform.position = p + Vector3.up * 0.05f;
        CableSuelto c = go.AddComponent<CableSuelto>();
        c.Armar();
        return c;
    }

    void Armar()
    {
        // El cable: tramo negro que cuelga del techo hasta el piso
        GameObject cable = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(cable.GetComponent<Collider>());
        cable.transform.SetParent(transform, false);
        cable.transform.localScale = new Vector3(0.025f, 1.3f, 0.025f);
        cable.transform.localPosition = new Vector3(0.1f, 1.3f, 0f);
        cable.transform.localRotation = Quaternion.Euler(0f, 0f, 8f);
        Material m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", new Color(0.05f, 0.05f, 0.05f));
        cable.GetComponent<Renderer>().sharedMaterial = m;

        GameObject ps = new GameObject("Chispas");
        ps.transform.SetParent(transform, false);
        chispas = ps.AddComponent<ParticleSystem>();
        chispas.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule mm = chispas.main;
        mm.loop = false;
        mm.playOnAwake = false;
        mm.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.5f);
        mm.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4f);
        mm.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
        mm.startColor = new ParticleSystem.MinMaxGradient(new Color(0.75f, 0.85f, 1f), new Color(1f, 0.95f, 0.7f));
        mm.gravityModifier = 1.2f;
        mm.simulationSpace = ParticleSystemSimulationSpace.World;
        ParticleSystem.EmissionModule e = chispas.emission;
        e.rateOverTime = 0f;
        ParticleSystem.ShapeModule sh = chispas.shape;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = 0.05f;
        ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = FuegoVisual.MaterialLlama;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        luz = new GameObject("Luz_Chispa").AddComponent<Light>();
        luz.transform.SetParent(transform, false);
        luz.transform.localPosition = Vector3.up * 0.3f;
        luz.type = LightType.Point;
        luz.color = new Color(0.6f, 0.75f, 1f);
        luz.range = 5f;
        luz.intensity = 0f;

        audioFuente = gameObject.AddComponent<AudioSource>();
        audioFuente.spatialBlend = 1f;
        audioFuente.maxDistance = 14f;
        audioFuente.rolloffMode = AudioRolloffMode.Linear;
    }

    void Update()
    {
        if (CamaraMuertes.Activa) return;
        luz.intensity = Mathf.MoveTowards(luz.intensity, 0f, Time.deltaTime * 40f);
        if (Time.time >= proximaChispa)
        {
            proximaChispa = Time.time + Random.Range(0.25f, 1.3f);
            chispas.Emit(Random.Range(8, 22));
            luz.intensity = Random.Range(4f, 9f);
            audioFuente.PlayOneShot(SonidosSintetizados.Chispazo(), Random.Range(0.4f, 0.8f));
        }

        relojDano += Time.deltaTime;
        if (relojDano < 0.2f) return;
        float dt = relojDano;
        relojDano = 0f;
        Vector3 p = transform.position;

        if (jugador == null) jugador = FindAnyObjectByType<SaludJugador>();
        if (jugador != null && jugador.EstaVivo)
        {
            Vector3 d = jugador.transform.position - p; d.y = 0f;
            if (d.magnitude < Radio && Mathf.Abs(jugador.transform.position.y - p.y) < 1.5f)
            {
                jugador.RecibirDano(new InfoDano(DanoPorSegundo * dt, TipoDano.Electrico, gameObject, true));
                ControladorPrimeraPersona fp = jugador.GetComponent<ControladorPrimeraPersona>();
                if (fp != null) fp.AplicarSacudida(5f, 0.25f);
            }
        }

        int n = Physics.OverlapSphereNonAlloc(p + Vector3.up * 0.6f, Radio, cerca, ~0, QueryTriggerInteraction.Ignore);
        HashSet<SaludNPC> vistos = new HashSet<SaludNPC>();
        for (int i = 0; i < n; i++)
        {
            SaludNPC s = cerca[i].GetComponentInParent<SaludNPC>();
            if (s == null || !s.EstaVivo || !vistos.Add(s)) continue;
            s.RecibirDano(new InfoDano(DanoPorSegundo * dt, TipoDano.Electrico, gameObject, true));
        }
    }
}
