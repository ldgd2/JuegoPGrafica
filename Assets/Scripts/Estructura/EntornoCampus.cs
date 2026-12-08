using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// El campus alrededor de la FICCT, para que por las ventanas se vea afuera: pasto, calles, otras facultades
/// con sus ventanas, árboles (toborochis, palmeras, árboles de copa), postes de luz y autos estacionados.
/// Todo se crea por código y se agrupa en lotes estáticos (se dibuja barato).
/// </summary>
public static class EntornoCampus
{
    static readonly Rect patio = Rect.MinMaxRect(-40f, -98f, 58f, 58f);
    static readonly List<Rect> ocupado = new List<Rect>();
    static Transform raiz, modelos;

    /// <summary>Modelo real apoyado en el suelo (x, y en planta de Blender), girado y con su altura en metros.</summary>
    static GameObject Modelo(string nombre, float x, float y, float giro, float alto)
    {
        Quaternion rot = Quaternion.AngleAxis(-giro, CoordenadasFICCT.Direccion(0f, 0f, 1f)) *
                         Quaternion.LookRotation(CoordenadasFICCT.Direccion(0f, 1f, 0f), CoordenadasFICCT.Direccion(0f, 0f, 1f));
        GameObject g = ModelosReales.Crear(nombre, CoordenadasFICCT.B(x, y, zSuelo), rot, alto * CoordenadasFICCT.Escala, modelos);
        if (g == null) return null;
        foreach (Transform t in g.GetComponentsInChildren<Transform>()) t.gameObject.layer = 2;
        // Lejos y chico en pantalla: no se dibuja
        LODGroup lod = g.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(nombre == "Jacaranda" ? 0.02f : 0.012f, g.GetComponentsInChildren<Renderer>()) });
        lod.RecalculateBounds();
        return g;
    }

    static void Farola(float x, float y)
    {
        GameObject f = Modelo("Farola", x, y, Random.Range(0f, 360f), 4.6f);
        if (f == null) return;
        // Punto de la lámpara (HoraDelDia enciende aquí la luz de noche)
        Bounds b = ModelosReales.Limites(f);
        Transform l = new GameObject("Poste_Lampara").transform;
        l.SetParent(f.transform, true);
        l.position = new Vector3(b.center.x, b.max.y - 0.25f, b.center.z);
    }

    /// <summary>Repite la textura según el tamaño de la caja (sin estirarla).</summary>
    static GameObject Repetir(GameObject g, float u, float v)
    {
        MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        mpb.SetVector("_BaseMap_ST", new Vector4(u, v, 0f, 0f));
        g.GetComponent<Renderer>().SetPropertyBlock(mpb);
        return g;
    }
    static float zSuelo;

    public static void Construir()
    {
        if (!CoordenadasFICCT.Listo || GameObject.Find("Entorno_Campus") != null) return;
        Random.State antes = Random.state;
        Random.InitState(20260518);   // el mismo campus en cada partida
        ocupado.Clear();
        ocupado.Add(patio);
        raiz = new GameObject("Entorno_Campus").transform;
        // El suelo de afuera está a la altura del piso del patio (z = 0 del modelo), no del piso del edificio.
        zSuelo = -0.02f;

        Material pasto = ModelosReales.Suelo("leafy_grass", new Color(0.92f, 0.95f, 0.85f), 1f);
        Material asfalto = ModelosReales.Suelo("asphalt_02", Color.white, 1f);
        Material vereda = ModelosReales.Suelo("concrete_pavement", Color.white, 1f);
        Material pintura = Mat(new Color(0.9f, 0.88f, 0.7f), 0f, 0.2f);

        // Suelo y calles (en coordenadas de Blender: X, Y en planta; Z arriba)
        // Pasto alrededor del patio (sin taparlo: el patio tiene su propio piso, rampas y jardineras)
        const float x0 = -38f, x1 = 56f, y0 = -96f, y1 = 56f, borde = 300f;
        (float cx, float cy, float sx, float sy)[] franjas =
        {
            ((x0 + x1) * 0.5f, y1 + borde * 0.5f, x1 - x0 + 2f * borde, borde),   // norte
            ((x0 + x1) * 0.5f, y0 - borde * 0.5f, x1 - x0 + 2f * borde, borde),   // sur
            (x1 + borde * 0.5f, (y0 + y1) * 0.5f, borde, y1 - y0),               // este
            (x0 - borde * 0.5f, (y0 + y1) * 0.5f, borde, y1 - y0),               // oeste
        };
        foreach (var f in franjas)
            Repetir(Caja("Pasto", f.cx, f.cy, f.sx, f.sy, zSuelo - 0.4f, zSuelo, pasto, true), f.sx / 5f, f.sy / 5f);
        Calle(-118f, true, asfalto, vereda, pintura);     // avenida al sur
        Calle(82f, false, asfalto, vereda, pintura);      // calle al este
        Calle(-75f, false, asfalto, vereda, pintura);     // calle al oeste
        Calle(95f, true, asfalto, vereda, pintura);       // calle al norte

        // Otras facultades y módulos del campus
        (float x, float y, float sx, float sy, int pisos, Color c)[] edificios =
        {
            (-125f, -30f, 34f, 60f, 3, new Color(0.78f, 0.72f, 0.62f)),
            (-120f, 60f, 40f, 30f, 2, new Color(0.85f, 0.83f, 0.78f)),
            (130f, -40f, 30f, 70f, 4, new Color(0.72f, 0.55f, 0.45f)),
            (125f, 55f, 45f, 28f, 2, new Color(0.8f, 0.8f, 0.82f)),
            (10f, 140f, 70f, 26f, 3, new Color(0.75f, 0.7f, 0.6f)),
            (-60f, 150f, 30f, 30f, 5, new Color(0.65f, 0.68f, 0.72f)),
            (0f, -175f, 80f, 30f, 2, new Color(0.82f, 0.76f, 0.66f)),
            (110f, -165f, 36f, 36f, 3, new Color(0.7f, 0.66f, 0.6f)),
            (-115f, -160f, 40f, 34f, 3, new Color(0.84f, 0.8f, 0.72f)),
        };
        foreach (var e in edificios) Facultad(e.x, e.y, e.sx, e.sy, e.pisos, e.c);

        StaticBatchingUtility.Combine(raiz.gameObject);   // lo hecho con cajas; los modelos van aparte
        modelos = new GameObject("Entorno_Campus_Modelos").transform;

        // Autos estacionados junto a las calles (tapados con lona)
        for (float x = -60f; x < 70f; x += Random.Range(5.5f, 11f)) Modelo("AutoCubierto", x, -110.5f, 90f + Random.Range(-3f, 3f), 1.4f);
        for (float y = -100f; y < 80f; y += Random.Range(5.5f, 12f)) Modelo("AutoCubierto", 74.5f, y, Random.Range(-3f, 3f), 1.4f);

        // Farolas
        for (float x = -70f; x <= 80f; x += 22f) { Farola(x, -112.5f); Farola(x, 89f); }
        for (float y = -110f; y <= 90f; y += 22f) { Farola(76f, y); Farola(-69f, y); }

        // Bancas e hidrantes junto al patio
        for (int i = 0; i < 6; i++) Modelo("Banca", -30f + i * 15f, -101f, 180f, 0.87f);
        Modelo("Hidrante", 60f, -104f, Random.Range(0f, 360f), 0.8f);
        Modelo("Hidrante", -44f, 30f, Random.Range(0f, 360f), 0.8f);
        Modelo("Hidrante", 60f, 52f, Random.Range(0f, 360f), 0.8f);

        // Jacarandás y arbustos: fuera del patio, de las calles y de los edificios
        int arboles = 0, arbustos = 0;
        for (int intento = 0; intento < 900 && (arboles < 18 || arbustos < 55); intento++)
        {
            float ang = Random.value * Mathf.PI * 2f, r = Random.Range(45f, 170f);
            float x = Mathf.Cos(ang) * r, y = Mathf.Sin(ang) * r - 20f;
            bool arbol = arboles < 18 && Random.value < 0.4f;
            if (!arbol && arbustos >= 55) continue;
            if (Ocupado(x, y, arbol ? 6f : 1.5f)) continue;
            if (arbol)
            {
                Modelo("Jacaranda", x, y, Random.Range(0f, 360f), Random.Range(9f, 13f));
                ocupado.Add(new Rect(x - 5f, y - 5f, 10f, 10f));
                arboles++;
            }
            else
            {
                Modelo("Arbusto_" + "abcd"[Random.Range(0, 4)], x, y, Random.Range(0f, 360f), Random.Range(1.0f, 1.9f));
                ocupado.Add(new Rect(x - 1.2f, y - 1.2f, 2.4f, 2.4f));
                arbustos++;
            }
        }
        // Una fila de arbustos contra el muro del patio
        for (float x = -36f; x < 55f; x += Random.Range(3.5f, 6f))
            Modelo("Arbusto_" + "abcd"[Random.Range(0, 4)], x, 60f, Random.Range(0f, 360f), Random.Range(1.1f, 1.6f));

        Random.state = antes;
        Debug.Log($"FICCT: campus exterior listo ({arboles} jacarandás, {arbustos} arbustos, {edificios.Length} facultades).");
    }

    static bool Ocupado(float x, float y, float margen)
    {
        foreach (Rect r in ocupado)
            if (x > r.xMin - margen && x < r.xMax + margen && y > r.yMin - margen && y < r.yMax + margen) return true;
        return false;
    }

    static Material Mat(Color c, float metal, float liso)
    {
        Material m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Metallic", metal);
        m.SetFloat("_Smoothness", liso);
        return m;
    }

    /// <summary>Caja en coordenadas de Blender (centro en planta, de z0 a z1).</summary>
    static GameObject Caja(string nombre, float x, float y, float sx, float sy, float z0, float z1, Material m, bool colision, float giro = 0f)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = nombre;
        g.layer = 2;   // fuera del NavMesh del edificio
        g.transform.SetParent(raiz, true);
        g.transform.position = CoordenadasFICCT.B(x, y, (z0 + z1) * 0.5f);
        g.transform.rotation = Quaternion.AngleAxis(-giro, CoordenadasFICCT.Direccion(0f, 0f, 1f)) *
                               Quaternion.LookRotation(CoordenadasFICCT.Direccion(0f, 1f, 0f), CoordenadasFICCT.Direccion(0f, 0f, 1f));
        g.transform.localScale = new Vector3(sx, z1 - z0, sy) * CoordenadasFICCT.Escala;
        g.GetComponent<Renderer>().sharedMaterial = m;
        if (!colision) Object.Destroy(g.GetComponent<Collider>());
        return g;
    }

    static GameObject Forma(PrimitiveType tipo, string nombre, Vector3 b, Vector3 escala, Material m, bool colision)
    {
        GameObject g = GameObject.CreatePrimitive(tipo);
        g.name = nombre;
        g.layer = 2;   // fuera del NavMesh del edificio
        g.transform.SetParent(raiz, true);
        g.transform.position = CoordenadasFICCT.B(b.x, b.y, b.z);
        g.transform.rotation = Quaternion.LookRotation(CoordenadasFICCT.Direccion(0f, 1f, 0f), CoordenadasFICCT.Direccion(0f, 0f, 1f));
        g.transform.localScale = escala * CoordenadasFICCT.Escala;
        g.GetComponent<Renderer>().sharedMaterial = m;
        if (!colision) Object.Destroy(g.GetComponent<Collider>());
        return g;
    }

    static void Calle(float pos, bool ejeX, Material asfalto, Material vereda, Material pintura)
    {
        const float largo = 360f, ancho = 12f;
        float cx = ejeX ? 0f : pos, cy = ejeX ? pos : -20f;
        float sx = ejeX ? largo : ancho, sy = ejeX ? ancho : largo;
        Repetir(Caja("Calle", cx, cy, sx, sy, zSuelo - 0.05f, zSuelo + 0.02f, asfalto, true), sx / 6f, sy / 6f);
        for (int lado = -1; lado <= 1; lado += 2)
        {
            float off = (ancho * 0.5f + 1.25f) * lado;
            Repetir(Caja("Vereda", cx + (ejeX ? 0f : off), cy + (ejeX ? off : 0f), ejeX ? largo : 2.5f, ejeX ? 2.5f : largo, zSuelo, zSuelo + 0.15f, vereda, true),
                (ejeX ? largo : 2.5f) / 2.5f, (ejeX ? 2.5f : largo) / 2.5f);
        }
        for (float t = -largo * 0.5f; t < largo * 0.5f; t += 6f)
            Caja("Linea", ejeX ? t : pos, ejeX ? pos : t - 20f, ejeX ? 3f : 0.15f, ejeX ? 0.15f : 3f, zSuelo + 0.02f, zSuelo + 0.03f, pintura, false);
        Rect r = ejeX ? new Rect(-largo * 0.5f, pos - ancho * 0.5f - 3f, largo, ancho + 6f) : new Rect(pos - ancho * 0.5f - 3f, -20f - largo * 0.5f, ancho + 6f, largo);
        ocupado.Add(r);
    }

    static Texture2D texVentanas;

    /// <summary>Fachada con filas de ventanas (textura generada, repetida según el tamaño).</summary>
    static Texture2D TexturaVentanas()
    {
        if (texVentanas != null) return texVentanas;
        const int t = 64;
        texVentanas = new Texture2D(t, t, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "Fachada_Ventanas" };
        Color muro = Color.white, vidrio = new Color(0.18f, 0.24f, 0.3f), marco = new Color(0.55f, 0.55f, 0.55f);
        for (int x = 0; x < t; x++)
            for (int y = 0; y < t; y++)
            {
                bool enVentana = x >= 10 && x < 54 && y >= 18 && y < 50;
                bool borde = enVentana && (x < 12 || x >= 52 || y < 20 || y >= 48 || x == 31 || x == 32);
                Color c = borde ? marco : enVentana ? Color.Lerp(vidrio, new Color(0.45f, 0.55f, 0.65f), y / (float)t * 0.6f) : muro;
                texVentanas.SetPixel(x, y, c);
            }
        texVentanas.Apply(true);
        return texVentanas;
    }

    static void Facultad(float x, float y, float sx, float sy, int pisos, Color color)
    {
        float alto = pisos * 3.6f;
        Material m = Mat(color, 0f, 0.15f);
        m.SetTexture("_BaseMap", TexturaVentanas());
        GameObject g = Caja("Facultad", x, y, sx, sy, zSuelo, zSuelo + alto, m, true);
        // Una ventana cada ~3,5 m de fachada y por piso (las caras laterales repiten igual)
        m.SetTextureScale("_BaseMap", new Vector2(Mathf.Max(sx, sy) / 3.5f, pisos));
        Material techo = Mat(color * 0.7f, 0f, 0.1f);
        Caja("Facultad_Techo", x, y, sx + 0.6f, sy + 0.6f, zSuelo + alto, zSuelo + alto + 0.5f, techo, false);
        Caja("Facultad_Tanque", x + sx * 0.25f, y, 3f, 3f, zSuelo + alto + 0.5f, zSuelo + alto + 3f, Mat(new Color(0.85f, 0.85f, 0.85f), 0f, 0.3f), false);
        ocupado.Add(new Rect(x - sx * 0.5f - 4f, y - sy * 0.5f - 4f, sx + 8f, sy + 8f));
    }
}
