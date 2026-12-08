using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Un tramo de escalera que se viene abajo de verdad: se cortan los triángulos del tramo de la malla
/// (y su colisionador), los pedazos caen con física y el NavMesh se recalcula, así que hay que buscar otra salida.
/// Quien esté encima cae por el hueco.
/// </summary>
public static class ColapsoEscalera
{
    static readonly string[] mallasPrincipal = { "Escaleras_Estructura_Concreto", "Escaleras_Barandas_Cristal", "Escaleras_Pasamanos_Metal" };
    static readonly string[] mallasEmergencia = { "Escalera_Emergencia_Estructura", "Escaleras_Pasamanos_Metal" };

    static float Descanso(int pisoArriba) => (AmbientacionFICCT.PisoZ(pisoArriba - 1) + AmbientacionFICCT.PisoZ(pisoArriba)) * 0.5f;

    /// <summary>Se cae el tramo de la escalera PRINCIPAL que llega al piso indicado (desde el descanso).</summary>
    public static Vector3 Principal(int pisoArriba)
    {
        float z0 = Descanso(pisoArriba) + 0.12f, z1 = AmbientacionFICCT.PisoZ(pisoArriba) - 0.12f;
        return Colapsar(mallasPrincipal, new Vector3(-17.5f, -33.3f, z0), new Vector3(-5.5f, -27.1f, z1));
    }

    /// <summary>Se cae el tramo de la escalera de EMERGENCIA que llega al piso indicado (desde el descanso).</summary>
    public static Vector3 Emergencia(int pisoArriba)
    {
        float z0 = Descanso(pisoArriba) + 0.12f, z1 = AmbientacionFICCT.PisoZ(pisoArriba) - 0.12f;
        return Colapsar(mallasEmergencia, new Vector3(21.8f, 20.2f, z0), new Vector3(27.3f, 28.8f, z1));
    }

    /// <summary>Corta lo que haya dentro de la caja (coordenadas de Blender) y lo deja caer. Devuelve el centro (mundo).</summary>
    public static Vector3 Colapsar(string[] mallas, Vector3 bMin, Vector3 bMax)
    {
        Bounds caja = new Bounds(CoordenadasFICCT.B(bMin.x, bMin.y, bMin.z), Vector3.zero);
        for (int k = 1; k < 8; k++)
        {
            caja.Encapsulate(CoordenadasFICCT.B((k & 1) != 0 ? bMax.x : bMin.x, (k & 2) != 0 ? bMax.y : bMin.y, (k & 4) != 0 ? bMax.z : bMin.z));
        }
        Physics.SyncTransforms();
        int cortados = 0;
        foreach (MeshFilter mf in Object.FindObjectsByType<MeshFilter>())
        {
            if (mf == null || mf.sharedMesh == null || System.Array.IndexOf(mallas, mf.gameObject.name) < 0) continue;
            if (!mf.sharedMesh.isReadable)
            {
                Debug.LogWarning($"ColapsoEscalera: {mf.name} no es legible (Read/Write).");
                continue;
            }
            cortados += Cortar(mf, caja);
        }

        Vector3 centro = caja.center;
        EfectosEstructura.Polvo(centro, 3f);
        EfectosEstructura.SonidoDerrumbe(centro, 1f);
        // Escombros sueltos que lastiman al caer
        for (int i = 0; i < 10; i++)
        {
            Vector3 p = new Vector3(Random.Range(caja.min.x, caja.max.x), caja.max.y, Random.Range(caja.min.z, caja.max.z));
            EdificioDestructible.CrearEscombro(p, Random.Range(0.15f, 0.45f), new Color(0.55f, 0.54f, 0.5f), null,
                Vector3.down * 2f + Random.insideUnitSphere, true);
        }
        // Por si el NavMesh tarda en recalcular: nadie intenta pasar por el hueco.
        GameObject bloqueo = new GameObject("Hueco_Escalera");
        bloqueo.transform.position = centro;
        UnityEngine.AI.NavMeshObstacle obs = bloqueo.AddComponent<UnityEngine.AI.NavMeshObstacle>();
        obs.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
        obs.size = caja.size + new Vector3(0.2f, 0.4f, 0.2f);
        obs.carving = true;

        EdificioDestructible.AvisarCambioEstructura();
        Debug.Log($"ColapsoEscalera: {cortados} triángulos se vinieron abajo.");
        return centro;
    }

    static int Cortar(MeshFilter mf, Bounds caja)
    {
        Mesh m = mf.sharedMesh;
        Transform t = mf.transform;
        Vector3[] v = m.vertices;
        Vector3[] w = new Vector3[v.Length];
        for (int i = 0; i < v.Length; i++) w[i] = t.TransformPoint(v[i]);

        int subs = m.subMeshCount;
        List<int>[] quedan = new List<int>[subs];
        List<int>[] caen = new List<int>[subs];
        int total = 0;
        for (int s = 0; s < subs; s++)
        {
            int[] tri = m.GetTriangles(s);
            quedan[s] = new List<int>(tri.Length);
            caen[s] = new List<int>();
            for (int i = 0; i < tri.Length; i += 3)
            {
                Vector3 c = (w[tri[i]] + w[tri[i + 1]] + w[tri[i + 2]]) / 3f;
                List<int> destino = caja.Contains(c) ? caen[s] : quedan[s];
                destino.Add(tri[i]); destino.Add(tri[i + 1]); destino.Add(tri[i + 2]);
            }
            total += caen[s].Count / 3;
        }
        if (total == 0) return 0;

        Mesh nueva = Object.Instantiate(m);
        nueva.name = m.name + "_Colapsada";
        for (int s = 0; s < subs; s++) nueva.SetTriangles(quedan[s], s);
        nueva.RecalculateBounds();
        mf.sharedMesh = nueva;
        MeshCollider mc = mf.GetComponent<MeshCollider>();
        if (mc != null) { mc.sharedMesh = null; mc.sharedMesh = nueva; }

        // Lo que cae, en 3 pedazos a lo largo del tramo
        Material[] mats = mf.GetComponent<MeshRenderer>() != null ? mf.GetComponent<MeshRenderer>().sharedMaterials : new Material[0];
        bool largoEnX = caja.size.x >= caja.size.z;
        const int Pedazos = 3;
        for (int pz = 0; pz < Pedazos; pz++)
        {
            float a0 = Mathf.Lerp(largoEnX ? caja.min.x : caja.min.z, largoEnX ? caja.max.x : caja.max.z, pz / (float)Pedazos);
            float a1 = Mathf.Lerp(largoEnX ? caja.min.x : caja.min.z, largoEnX ? caja.max.x : caja.max.z, (pz + 1) / (float)Pedazos);
            Dictionary<int, int> mapa = new Dictionary<int, int>();
            List<Vector3> vs = new List<Vector3>();
            List<int>[] tris = new List<int>[subs];
            Vector3 suma = Vector3.zero;
            int cuenta = 0;
            for (int s = 0; s < subs; s++)
            {
                tris[s] = new List<int>();
                List<int> lista = caen[s];
                for (int i = 0; i < lista.Count; i += 3)
                {
                    Vector3 c = (w[lista[i]] + w[lista[i + 1]] + w[lista[i + 2]]) / 3f;
                    float a = largoEnX ? c.x : c.z;
                    if (a < a0 || (a >= a1 && pz < Pedazos - 1)) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int idx = lista[i + k];
                        if (!mapa.TryGetValue(idx, out int nuevo)) { nuevo = vs.Count; mapa[idx] = nuevo; vs.Add(w[idx]); suma += w[idx]; cuenta++; }
                        tris[s].Add(nuevo);
                    }
                }
            }
            if (cuenta < 4) continue;
            Vector3 centro = suma / cuenta;
            for (int i = 0; i < vs.Count; i++) vs[i] -= centro;
            Mesh trozo = new Mesh { name = mf.name + "_Trozo" };
            if (vs.Count > 65000) trozo.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            trozo.SetVertices(vs);
            trozo.subMeshCount = subs;
            for (int s = 0; s < subs; s++) trozo.SetTriangles(tris[s], s);
            trozo.RecalculateNormals();
            trozo.RecalculateBounds();

            GameObject go = new GameObject(mf.name + "_Pedazo");
            go.transform.position = centro;
            go.AddComponent<MeshFilter>().sharedMesh = trozo;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.center = trozo.bounds.center;
            bc.size = Vector3.Max(trozo.bounds.size, Vector3.one * 0.15f);
            Rigidbody rb = go.AddComponent<Rigidbody>();
            rb.mass = Mathf.Clamp(trozo.bounds.size.x * trozo.bounds.size.y * trozo.bounds.size.z * 600f, 40f, 900f);
            rb.linearVelocity = Vector3.down * Random.Range(0.5f, 2f);
            rb.angularVelocity = Random.insideUnitSphere * 0.8f;
            go.AddComponent<EscombroPesado>();
        }
        return total;
    }
}

/// <summary>Pedazo grande de estructura: aplasta a quien le cae encima.</summary>
public class EscombroPesado : MonoBehaviour
{
    float creado;
    void Awake() => creado = Time.time;

    void OnCollisionEnter(Collision c)
    {
        if (Time.time - creado > 8f || c.relativeVelocity.magnitude < 3f) return;
        IDanable d = c.collider.GetComponentInParent<SaludNPC>() as IDanable ?? c.collider.GetComponentInParent<SaludJugador>();
        if (d != null && d.EstaVivo)
        {
            d.RecibirDano(new InfoDano(c.relativeVelocity.magnitude * 18f, TipoDano.Derrumbe, gameObject, true,
                c.GetContact(0).point, Vector3.down));
        }
    }
}
