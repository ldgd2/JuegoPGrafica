using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Memorial de la pantalla de resultados: una fila de retratos de cada persona que murió en el accidente,
/// con su nombre, fecha de nacimiento y fecha de fallecimiento debajo.
/// Los retratos se renderizan en vivo desde un pequeño "estudio" fuera del mapa.
/// </summary>
public static class MemorialBajas
{
    const float AltoDisponible = 560f;   // en unidades de la referencia 1920×1080
    static readonly Vector3 origenEstudio = new Vector3(0f, -2000f, 0f);

    /// <summary>Construye el memorial dentro de 'fondo'. Devuelve false si no hubo víctimas.</summary>
    public static bool Construir(Transform fondo, RectTransform tarjeta, Font fuente)
    {
        IReadOnlyList<Baja> bajas = RegistroBajas.Bajas;
        if (bajas.Count == 0)
        {
            return false;
        }

        // La tarjeta de resultados sube para dejar espacio abajo.
        if (tarjeta != null)
        {
            tarjeta.anchorMin = tarjeta.anchorMax = new Vector2(0.5f, 1f);
            tarjeta.pivot = new Vector2(0.5f, 1f);
            tarjeta.anchoredPosition = new Vector2(0f, -18f);
            tarjeta.sizeDelta = new Vector2(820f, 480f);
        }

        GameObject zona = new GameObject("Memorial");
        zona.transform.SetParent(fondo, false);
        RectTransform rz = zona.AddComponent<RectTransform>();
        rz.anchorMin = new Vector2(0f, 0f);
        rz.anchorMax = new Vector2(1f, 0f);
        rz.pivot = new Vector2(0.5f, 0f);
        rz.anchoredPosition = new Vector2(0f, 10f);
        rz.sizeDelta = new Vector2(0f, AltoDisponible);

        Text titulo = Texto(zona.transform, fuente, $"EN MEMORIA  ·  {bajas.Count} {(bajas.Count == 1 ? "VÍCTIMA" : "VÍCTIMAS")} DEL ACCIDENTE",
            32, FontStyle.Bold, new Color(0.9f, 0.86f, 0.78f));
        RectTransform rt = titulo.rectTransform;
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -4f);
        rt.sizeDelta = new Vector2(0f, 44f);

        // Distribución en filas
        int n = bajas.Count;
        int filas = n <= 10 ? 1 : n <= 24 ? 2 : 3;
        int porFila = Mathf.CeilToInt(n / (float)filas);
        float altoFila = (AltoDisponible - 50f) / filas;
        float anchoTarjeta = Mathf.Min(170f, 1860f / porFila - 12f);
        float altoRetrato = Mathf.Min(anchoTarjeta * 1.25f, altoFila - 118f);
        anchoTarjeta = Mathf.Min(anchoTarjeta, altoRetrato / 1.25f + 20f);
        int tamFuente = Mathf.Clamp(Mathf.RoundToInt(anchoTarjeta * 0.13f), 14, 22);

        Transform estudio = new GameObject("Estudio_Memorial").transform;
        estudio.position = origenEstudio;

        for (int i = 0; i < n; i++)
        {
            int fila = i / porFila;
            int col = i % porFila;
            int enEstaFila = Mathf.Min(porFila, n - fila * porFila);
            float x = (col - (enEstaFila - 1) * 0.5f) * (anchoTarjeta + 12f);
            float y = -54f - fila * altoFila;

            Baja b = bajas[i];
            RenderTexture rtex = Retrato(estudio, b, i);

            GameObject tarj = new GameObject($"Victima_{i}");
            tarj.transform.SetParent(zona.transform, false);
            RectTransform rtt = tarj.AddComponent<RectTransform>();
            rtt.anchorMin = rtt.anchorMax = new Vector2(0.5f, 1f);
            rtt.pivot = new Vector2(0.5f, 1f);
            rtt.anchoredPosition = new Vector2(x, y);
            rtt.sizeDelta = new Vector2(anchoTarjeta, altoFila - 6f);
            Image marco = tarj.AddComponent<Image>();
            marco.color = b.ControladaPorJugador ? new Color(0.22f, 0.18f, 0.12f, 0.95f) : new Color(0.1f, 0.1f, 0.11f, 0.95f);

            GameObject foto = new GameObject("Retrato");
            foto.transform.SetParent(tarj.transform, false);
            RectTransform rf = foto.AddComponent<RectTransform>();
            rf.anchorMin = rf.anchorMax = new Vector2(0.5f, 1f);
            rf.pivot = new Vector2(0.5f, 1f);
            rf.anchoredPosition = new Vector2(0f, -6f);
            rf.sizeDelta = new Vector2(anchoTarjeta - 12f, altoRetrato);
            RawImage ri = foto.AddComponent<RawImage>();
            ri.texture = rtex;

            string marca = b.ControladaPorJugador ? "  (tú)" : "";
            Text nombre = Texto(tarj.transform, fuente, b.Nombre + marca, tamFuente, FontStyle.Bold, Color.white);
            Colocar(nombre.rectTransform, -10f - altoRetrato, 2.4f * tamFuente);
            Text fechas = Texto(tarj.transform, fuente,
                $"{IdentidadPersona.Fecha(b.Nacimiento)} – {IdentidadPersona.Fecha(b.Fallecimiento)}",
                tamFuente - 1, FontStyle.Normal, new Color(0.85f, 0.82f, 0.74f));
            Colocar(fechas.rectTransform, -10f - altoRetrato - 2.4f * tamFuente, 1.4f * tamFuente);
            Text causa = Texto(tarj.transform, fuente, b.Causa, tamFuente - 2, FontStyle.Italic, new Color(0.65f, 0.65f, 0.65f));
            Colocar(causa.rectTransform, -10f - altoRetrato - 3.8f * tamFuente, 1.4f * tamFuente);
        }
        return true;
    }

    static void Colocar(RectTransform r, float y, float alto)
    {
        r.anchorMin = new Vector2(0f, 1f);
        r.anchorMax = new Vector2(1f, 1f);
        r.pivot = new Vector2(0.5f, 1f);
        r.anchoredPosition = new Vector2(0f, y);
        r.sizeDelta = new Vector2(-6f, alto);
    }

    static Text Texto(Transform padre, Font fuente, string s, int tam, FontStyle estilo, Color color)
    {
        GameObject go = new GameObject("Texto");
        go.transform.SetParent(padre, false);
        go.AddComponent<RectTransform>();
        Text t = go.AddComponent<Text>();
        t.font = fuente;
        t.text = s;
        t.fontSize = tam;
        t.fontStyle = estilo;
        t.color = color;
        t.alignment = TextAnchor.UpperCenter;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    /// <summary>Crea la figura de la persona en el estudio y una cámara que la retrata en una RenderTexture.</summary>
    public static RenderTexture Retrato(Transform estudio, Baja b, int indice)
    {
        Vector3 basePos = origenEstudio + new Vector3(indice * 6f, 0f, 0f);

        PersonaAnimada persona = PersonaAnimada.Construir(estudio, b);
        Transform figura = persona != null ? persona.transform
            : FiguraPersona.Construir(estudio, b.ColorRopa, b.ColorPiel, b.ColorPelo, b.EsMujer, b.Rol.StartsWith("Docente"));
        figura.position = basePos;
        // La cámara del retrato está delante (hacia -Z). El modelo 3D ya trae su giro de 180° al construirse
        // (mira hacia +Z de su padre): girarlo otra vez lo dejaba DE ESPALDAS en la foto de la tarjeta.
        // La figura de piezas simples sí necesita el giro.
        float frente = persona != null ? 0f : 180f;
        figura.rotation = Quaternion.Euler(0f, frente + Random.Range(-15f, 15f), 0f);
        figura.gameObject.AddComponent<GiroLento>();

        // Fondo y luces
        GameObject fondo = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.Destroy(fondo.GetComponent<Collider>());
        fondo.transform.SetParent(estudio, false);
        fondo.transform.position = basePos + new Vector3(0f, 1.3f, 1.2f);
        fondo.transform.localScale = new Vector3(3f, 3f, 1f);
        ObjetoLanzable.Pintar(fondo, new Color(0.16f, 0.15f, 0.14f));

        Light clave = new GameObject("LuzClave").AddComponent<Light>();
        clave.transform.SetParent(estudio, false);
        clave.type = LightType.Spot;
        clave.spotAngle = 60f;
        clave.range = 8f;
        clave.intensity = 14f;
        clave.color = new Color(1f, 0.93f, 0.82f);
        clave.transform.position = basePos + new Vector3(-1.4f, 2.6f, -2.2f);
        clave.transform.LookAt(basePos + Vector3.up * 1.4f);

        Light relleno = new GameObject("LuzRelleno").AddComponent<Light>();
        relleno.transform.SetParent(estudio, false);
        relleno.type = LightType.Point;
        relleno.range = 5f;
        relleno.intensity = 2.5f;
        relleno.color = new Color(0.7f, 0.78f, 1f);
        relleno.transform.position = basePos + new Vector3(1.6f, 1.6f, -1.5f);

        RenderTexture rt = new RenderTexture(256, 320, 16) { name = $"Retrato_{indice}" };
        Camera cam = new GameObject("CamRetrato").AddComponent<Camera>();
        cam.transform.SetParent(estudio, false);
        float alto = b.Estatura > 0.5f ? b.Estatura : 1.7f;
        cam.transform.position = basePos + new Vector3(0f, alto - 0.3f, -1.9f);
        cam.transform.LookAt(basePos + new Vector3(0f, alto - 0.45f, 0f));
        cam.fieldOfView = 30f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 6f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.1f, 0.1f, 0.1f);
        cam.targetTexture = rt;
        cam.depth = -50;
        return rt;
    }

    class GiroLento : MonoBehaviour
    {
        float fase;
        Quaternion inicial;
        void Start() { inicial = transform.rotation; fase = Random.value * 10f; }
        void Update() { transform.rotation = inicial * Quaternion.Euler(0f, Mathf.Sin(Time.unscaledTime * 0.4f + fase) * 18f, 0f); }
    }
}
