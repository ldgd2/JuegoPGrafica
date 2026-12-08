using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Solo se dibuja lo que puedes ver: estando dentro del edificio se dibujan tu piso y los vecinos (por las
/// escaleras), no los demás; los objetos chicos lejanos y las personas de otros pisos o muy lejos tampoco.
/// Nada deja de funcionar: la física, el fuego, el humo y la gente siguen igual; solo no se dibujan
/// (forceRenderingOff). Los muros exteriores y lo que ocupa varios pisos siempre se ven (desde las ventanas).
/// </summary>
public class CullingPorPisos : MonoBehaviour
{
    const float DistanciaChicos = 30f, DistanciaPersonas = 70f;
    readonly List<Renderer>[] porPiso = { new List<Renderer>(), new List<Renderer>(), new List<Renderer>(), new List<Renderer>(), new List<Renderer>() };
    readonly List<(Renderer r, int piso)> chicos = new List<(Renderer, int)>();
    readonly bool[] visible = { true, true, true, true, true };
    readonly Dictionary<NPCBase, Renderer[]> personas = new Dictionary<NPCBase, Renderer[]>();
    float reloj, relojLista;
    bool todoVisible = true;

    public static CullingPorPisos Preparar()
    {
        if (!CoordenadasFICCT.Listo) return null;
        CullingPorPisos c = FindAnyObjectByType<CullingPorPisos>();
        if (c == null) c = new GameObject("CullingPorPisos").AddComponent<CullingPorPisos>();
        c.Recolectar();
        return c;
    }

    void Recolectar()
    {
        foreach (var l in porPiso) l.Clear();
        chicos.Clear();
        int total = 0;
        foreach (Renderer r in FindObjectsByType<Renderer>())
        {
            if (r == null || r is SkinnedMeshRenderer || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
            if (r.GetComponentInParent<NPCBase>() != null || r.GetComponentInParent<Camera>() != null || r.GetComponentInParent<CharacterController>() != null) continue;
            Bounds b = r.bounds;
            Vector3 a = CoordenadasFICCT.ABlender(b.min), c = CoordenadasFICCT.ABlender(b.max);
            Vector3 bmin = Vector3.Min(a, c), bmax = Vector3.Max(a, c);
            // fuera del edificio (campus, patio)
            if (bmax.x < -28.8f || bmin.x > 28.8f || bmax.y < -50.3f || bmin.y > 50.3f) continue;
            // ocupa varios pisos (escaleras, columnas) o está en el borde exterior (se ve desde afuera y por las ventanas)
            if (bmax.z - bmin.z > 6f) continue;
            if (bmin.x < -26.6f || bmax.x > 26.6f || bmin.y < -48.2f || bmax.y > 48.2f) continue;
            int piso = Mathf.Clamp(CoordenadasFICCT.PisoDeZ((bmin.z + bmax.z) * 0.5f), 1, 4);
            porPiso[piso].Add(r);
            if (b.size.magnitude < 1.2f * CoordenadasFICCT.Escala) chicos.Add((r, piso));
            total++;
        }
        todoVisible = false;
        for (int i = 0; i < visible.Length; i++) visible[i] = true;
        Debug.Log($"CullingPorPisos: {total} objetos repartidos por piso ({chicos.Count} chicos con distancia).");
    }

    void Update()
    {
        reloj += Time.unscaledDeltaTime;
        if (reloj < 0.15f) return;
        reloj = 0f;

        Camera cam = Camera.main;
        bool mostrarTodo = CamaraMuertes.Activa || cam == null || !cam.isActiveAndEnabled;
        if (mostrarTodo)
        {
            if (!todoVisible) MostrarTodo();
            return;
        }
        todoVisible = false;

        Vector3 pos = cam.transform.position;
        Vector3 b = CoordenadasFICCT.ABlender(pos);
        bool adentro = Mathf.Abs(b.x) < 28.4f && Mathf.Abs(b.y) < 50f && b.z < CoordenadasFICCT.PisoP4 + 6f;
        int k = adentro ? CoordenadasFICCT.PisoDeZ(b.z) : 0;
        for (int p = 1; p <= 4; p++)
        {
            bool v = !adentro || Mathf.Abs(p - k) <= 1;
            if (v == visible[p]) continue;
            visible[p] = v;
            foreach (Renderer r in porPiso[p]) if (r != null) r.forceRenderingOff = !v;
        }

        // Objetos chicos: solo de cerca
        float d2 = DistanciaChicos * DistanciaChicos * CoordenadasFICCT.Escala * CoordenadasFICCT.Escala;
        foreach (var (r, piso) in chicos)
        {
            if (r == null || !visible[piso]) continue;
            r.forceRenderingOff = (r.bounds.center - pos).sqrMagnitude > d2;
        }

        // Personas: por el piso donde están ahora y la distancia
        relojLista += 0.15f;
        if (relojLista > 2f || personas.Count == 0)
        {
            relojLista = 0f;
            foreach (NPCBase n in FindObjectsByType<NPCBase>())
                if (!personas.ContainsKey(n)) personas[n] = null;
        }
        float dp2 = DistanciaPersonas * DistanciaPersonas;
        List<NPCBase> muertos = null;
        foreach (NPCBase n in new List<NPCBase>(personas.Keys))
        {
            if (n == null) { (muertos ??= new List<NPCBase>()).Add(n); continue; }
            Renderer[] rs = personas[n];
            if (rs == null || rs.Length == 0 || rs[0] == null) personas[n] = rs = n.GetComponentsInChildren<Renderer>(true);
            Vector3 np = n.transform.position;
            Vector3 nb = CoordenadasFICCT.ABlender(np);
            bool dentroN = Mathf.Abs(nb.x) < 28.4f && Mathf.Abs(nb.y) < 50f;
            int pisoN = Mathf.Clamp(CoordenadasFICCT.PisoDeZ(nb.z + 0.3f), 1, 4);
            bool ver = (!dentroN || visible[pisoN]) && (np - pos).sqrMagnitude < dp2;
            foreach (Renderer r in rs) if (r != null) r.forceRenderingOff = !ver;
        }
        if (muertos != null) foreach (NPCBase n in muertos) personas.Remove(n);
    }

    void MostrarTodo()
    {
        todoVisible = true;
        for (int p = 1; p <= 4; p++)
        {
            visible[p] = true;
            foreach (Renderer r in porPiso[p]) if (r != null) r.forceRenderingOff = false;
        }
        foreach (var (r, _) in chicos) if (r != null) r.forceRenderingOff = false;
        foreach (Renderer[] rs in personas.Values)
            if (rs != null) foreach (Renderer r in rs) if (r != null) r.forceRenderingOff = false;
    }
}
