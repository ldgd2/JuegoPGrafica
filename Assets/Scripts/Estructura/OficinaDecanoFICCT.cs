using UnityEngine;

/// <summary>
/// Construye y señaliza la Oficina del Decano de la FICCT (Ing. Peinado) en Planta Baja
/// (ala Norte-Este, acceso por la puerta en X=6.0, Y=36.50), agregando carteles visibles,
/// alfombra institucional, escritorio ejecutivo con placa, librero, estandarte y luz cálida.
/// </summary>
public static class OficinaDecanoFICCT
{
    public static GameObject Construir(GameObject edificio)
    {
        if (edificio == null || !CoordenadasFICCT.Listo)
        {
            return null;
        }

        GameObject existente = GameObject.Find("Oficina_Decano_IngPeinado");
        if (existente != null)
        {
            return existente;
        }

        GameObject raiz = new GameObject("Oficina_Decano_IngPeinado");
        raiz.transform.SetParent(edificio.transform, false);

        float z = CoordenadasFICCT.PisoP1;
        Font fuente = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        // 1. Cartel exterior sobre la puerta de entrada al Decanato (pasillo P1 mirando hacia -Y)
        CrearCartel(
            raiz.transform,
            "Cartel_Puerta_Decanato",
            "DECANATO",
            CoordenadasFICCT.B(6.0f, 36.28f, z + 2.65f),
            CoordenadasFICCT.Direccion(0f, -1f, 0f),
            new Color(0.10f, 0.16f, 0.30f),
            new Color(1f, 0.88f, 0.45f),
            1.8f, 0.50f, fuente);

        // 2. Cartel institucional interior sobre el muro Norte detrás del escritorio
        CrearCartel(
            raiz.transform,
            "Cartel_Interior_Decanato",
            "OFICINA DEL DECANO",
            CoordenadasFICCT.B(4.0f, 48.75f, z + 2.75f),
            CoordenadasFICCT.Direccion(0f, -1f, 0f),
            new Color(0.14f, 0.10f, 0.08f),
            new Color(0.98f, 0.92f, 0.72f),
            3.0f, 0.65f, fuente);

        // 3. Alfombra institucional vino/granate en el área del escritorio ejecutivo (sin collider para no trabar NavMesh)
        CrearCaja(
            raiz.transform,
            "Alfombra_Decano",
            CoordenadasFICCT.B(4.0f, 46.6f, z + 0.015f),
            CoordenadasFICCT.Tamano(5.8f, 3.6f, 0.025f),
            new Color(0.42f, 0.09f, 0.11f),
            conCollider: false);

        // 4. Placa frontal discreta del Decano delante del escritorio
        CrearCartel(
            raiz.transform,
            "Placa_Escritorio_Decano",
            "DECANO",
            CoordenadasFICCT.B(4.0f, 46.48f, z + 0.55f),
            CoordenadasFICCT.Direccion(0f, -1f, 0f),
            new Color(0.16f, 0.12f, 0.06f),
            new Color(1f, 0.85f, 0.35f),
            0.75f, 0.22f, fuente);

        // 5. Librero / archivero del Decano contra el muro Oeste de su oficina
        CrearCaja(
            raiz.transform,
            "Librero_Decano",
            CoordenadasFICCT.B(-5.7f, 46.2f, z + 1.10f),
            CoordenadasFICCT.Tamano(0.60f, 2.6f, 2.20f),
            new Color(0.28f, 0.17f, 0.10f),
            conCollider: true);

        // 6. Estandarte / asta institucional junto al escritorio
        CrearCaja(
            raiz.transform,
            "Asta_Bandera_Decano",
            CoordenadasFICCT.B(7.1f, 48.0f, z + 1.25f),
            CoordenadasFICCT.Tamano(0.08f, 0.08f, 2.50f),
            new Color(0.75f, 0.62f, 0.22f),
            conCollider: true);
        CrearCaja(
            raiz.transform,
            "Estandarte_FICCT",
            CoordenadasFICCT.B(7.1f, 47.72f, z + 1.95f),
            CoordenadasFICCT.Tamano(0.04f, 0.55f, 0.95f),
            new Color(0.10f, 0.24f, 0.52f),
            conCollider: false);

        // 7. Luz cálida de escritorio / oficina ejecutiva
        GameObject luzObj = new GameObject("Luz_Oficina_Decano");
        luzObj.transform.SetParent(raiz.transform, false);
        luzObj.transform.position = CoordenadasFICCT.B(4.0f, 46.5f, z + 3.2f);
        Light luz = luzObj.AddComponent<Light>();
        luz.type = LightType.Point;
        luz.color = new Color(1.0f, 0.93f, 0.78f);
        luz.intensity = 2.4f;
        luz.range = 12f;
        luz.shadows = LightShadows.None;

        return raiz;
    }

    static void CrearCaja(Transform padre, string nombre, Vector3 pos, Vector3 tamano, Color color, bool conCollider)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = nombre;
        go.transform.SetParent(padre, false);
        go.transform.position = pos;
        go.transform.localScale = tamano;

        if (!conCollider)
        {
            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
        }

        Renderer r = go.GetComponent<Renderer>();
        if (r != null)
        {
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", color);
            mpb.SetColor("_Color", color);
            r.SetPropertyBlock(mpb);
        }
    }

    static void CrearCartel(
        Transform padre,
        string nombre,
        string texto,
        Vector3 pos,
        Vector3 normalFrente,
        Color colorFondo,
        Color colorTexto,
        float ancho,
        float alto,
        Font fuente)
    {
        GameObject contenedor = new GameObject(nombre);
        contenedor.transform.SetParent(padre, false);
        contenedor.transform.position = pos;
        contenedor.transform.rotation = Quaternion.LookRotation(-normalFrente, Vector3.up);

        float esc = CoordenadasFICCT.Escala;
        GameObject fondo = GameObject.CreatePrimitive(PrimitiveType.Cube);
        fondo.name = "Placa";
        fondo.transform.SetParent(contenedor.transform, false);
        fondo.transform.localScale = new Vector3(ancho * esc, alto * esc, 0.04f * esc);
        Collider col = fondo.GetComponent<Collider>();
        if (col != null) Object.Destroy(col);

        Renderer r = fondo.GetComponent<Renderer>();
        if (r != null)
        {
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", colorFondo);
            mpb.SetColor("_Color", colorFondo);
            r.SetPropertyBlock(mpb);
        }

        GameObject txtObj = new GameObject("Texto");
        txtObj.transform.SetParent(contenedor.transform, false);
        txtObj.transform.localPosition = new Vector3(0f, 0f, -0.025f * esc);
        TextMesh tm = txtObj.AddComponent<TextMesh>();
        tm.text = texto;
        tm.font = fuente;
        tm.fontSize = 42;
        tm.characterSize = 0.042f * esc;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = colorTexto;
        tm.fontStyle = FontStyle.Bold;
    }
}
