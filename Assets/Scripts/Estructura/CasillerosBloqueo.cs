using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Con la explosión, casilleros metálicos se vuelcan y quedan delante de algunas puertas de aula.
/// Pesan mucho: según tu fuerza los puedes arrastrar (o tendrás que buscar otra salida).
/// </summary>
public static class CasillerosBloqueo
{
    static Material cuerpo, oscuro;

    public static int Colocar(int cantidad, Vector3 evitar)
    {
        DatosAmbientacion d = AmbientacionFICCT.Datos;
        if (d == null || d.aulas == null) return 0;
        List<AulaAmb> candidatas = new List<AulaAmb>();
        foreach (AulaAmb a in d.aulas)
        {
            if (a.puerta == null || a.puerta.Length < 2 || a.min == null || a.max == null) continue;
            if (AmbientacionFICCT.DentroDe(a, evitar, 1.5f)) continue;   // no encerramos al jugador en su aula
            candidatas.Add(a);
        }
        for (int i = candidatas.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (candidatas[i], candidatas[j]) = (candidatas[j], candidatas[i]);
        }
        int n = 0;
        foreach (AulaAmb a in candidatas)
        {
            if (n >= cantidad) break;
            Vector2 p = new Vector2(a.puerta[0], a.puerta[1]);
            // Hacia afuera del aula: el lado del rectángulo más cercano a la puerta
            float izq = p.x - a.min[0], der = a.max[0] - p.x, aba = p.y - a.min[1], arr = a.max[1] - p.y;
            float m = Mathf.Min(Mathf.Min(Mathf.Abs(izq), Mathf.Abs(der)), Mathf.Min(Mathf.Abs(aba), Mathf.Abs(arr)));
            Vector2 fuera = m == Mathf.Abs(izq) ? Vector2.left : m == Mathf.Abs(der) ? Vector2.right : m == Mathf.Abs(aba) ? Vector2.down : Vector2.up;
            Crear(p + fuera * 0.42f, fuera, AmbientacionFICCT.PisoZ(a.piso));
            n++;
        }
        return n;
    }

    static Material Mat(ref Material m, Color c)
    {
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Metallic", 0.6f);
            m.SetFloat("_Smoothness", 0.45f);
        }
        return m;
    }

    static GameObject Crear(Vector2 b, Vector2 fuera, float zPiso)
    {
        float e = CoordenadasFICCT.Escala;
        Vector3 tam = new Vector3(1.25f, 1.84f, 0.45f) * e;
        GameObject go = new GameObject("Casillero_Volcado");
        go.transform.position = CoordenadasFICCT.B(b.x, b.y, zPiso + 0.93f);
        go.transform.rotation = Quaternion.LookRotation(CoordenadasFICCT.Direccion(fuera.x, fuera.y, 0f), Vector3.up) *
                                Quaternion.Euler(0f, Random.Range(-9f, 9f), Random.Range(-3f, 3f));

        Pieza(go.transform, Vector3.zero, tam, Mat(ref cuerpo, new Color(0.36f, 0.43f, 0.5f)));
        // puertas: rendijas, rejillas y manijas en el frente
        float frente = tam.z * 0.5f + 0.004f * e;
        for (int k = 1; k < 3; k++)
            Pieza(go.transform, new Vector3(-tam.x * 0.5f + tam.x * k / 3f, 0f, frente), new Vector3(0.012f * e, tam.y * 0.96f, 0.01f * e), Mat(ref oscuro, new Color(0.08f, 0.09f, 0.1f)));
        for (int k = 0; k < 3; k++)
        {
            float x = -tam.x * 0.5f + tam.x * (k + 0.5f) / 3f;
            for (int r = 0; r < 4; r++)
                Pieza(go.transform, new Vector3(x, tam.y * 0.36f - r * 0.04f * e, frente), new Vector3(0.22f * e, 0.012f * e, 0.01f * e), oscuro);
            Pieza(go.transform, new Vector3(x + 0.13f * e, 0f, frente + 0.01f * e), new Vector3(0.025f * e, 0.12f * e, 0.03f * e), oscuro);
        }

        BoxCollider bc = go.AddComponent<BoxCollider>();
        bc.size = tam;
        Rigidbody rb = go.AddComponent<Rigidbody>();
        rb.mass = 120f;
        rb.linearDamping = 0.4f;
        rb.angularDamping = 0.8f;
        MuebleFisico mueble = go.AddComponent<MuebleFisico>();
        mueble.Tipo = TipoMueble.Estante;
        mueble.Lanzable = false;
        MuebleDestructible.Agregar(go, "casillero", 170f);
        UnityEngine.AI.NavMeshObstacle obs = go.AddComponent<UnityEngine.AI.NavMeshObstacle>();
        obs.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
        obs.size = tam;
        obs.carving = true;
        obs.carveOnlyStationary = true;
        EfectosEstructura.SonidoGolpe(go.transform.position, 0.8f);
        return go;
    }

    static void Pieza(Transform padre, Vector3 pos, Vector3 tam, Material m)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(padre, false);
        g.transform.localPosition = pos;
        g.transform.localScale = tam;
        g.GetComponent<Renderer>().sharedMaterial = m;
    }
}
