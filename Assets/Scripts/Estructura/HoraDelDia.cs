using System.Collections;
using UnityEngine;

/// <summary>
/// Cada partida empieza a una hora al azar: mañana, tarde, atardecer o clase nocturna.
/// Mueve el sol (o pone la luna), oscurece el cielo y el ambiente de noche y enciende los postes del campus.
/// De noche, cuando se corta la luz, solo quedan las luces de emergencia y las linternas que encuentres.
/// </summary>
public class HoraDelDia : MonoBehaviour
{
    public static float Hora { get; private set; } = 10f;
    public static bool EsDeNoche => Hora < 6.2f || Hora >= 18.9f;
    public static bool EsAtardecer => !EsDeNoche && Hora >= 17.4f;
    public static string Texto => $"{Mathf.FloorToInt(Hora):00}:{Mathf.FloorToInt(Hora % 1f * 60f):00}";

    public static string Momento =>
        EsDeNoche ? (Hora < 6.2f ? "madrugada" : "noche") :
        EsAtardecer ? "atardecer" :
        Hora < 12f ? "mañana" : "tarde";

    static bool aplicado;

    /// <summary>Cuánto más fuerte van las luces del edificio (de noche no hay sol que ayude).</summary>
    public static float FactorLucesInteriores => EsDeNoche ? 2.6f : EsAtardecer ? 1.8f : 1.3f;
    public static float FactorRangoInteriores => EsDeNoche ? 1.35f : EsAtardecer ? 1.2f : 1.1f;

    /// <summary>Elige la hora y prepara la luz. Llamar antes de que el humo guarde la niebla original.</summary>
    public static void Aplicar()
    {
        if (aplicado && FindAnyObjectByType<HoraDelDia>() != null) return;
        aplicado = true;
        float r = Random.value;
        // Para pruebas: FICCT_HORA=21.5 fuerza la hora (variable de entorno)
        string forzada = System.Environment.GetEnvironmentVariable("FICCT_HORA");
        if (!string.IsNullOrEmpty(forzada) && float.TryParse(forzada, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float hf))
        {
            Hora = Mathf.Repeat(hf, 24f);
            new GameObject("HoraDelDia").AddComponent<HoraDelDia>().Iluminar();
            return;
        }
        if (r < 0.45f) Hora = Random.Range(7.5f, 16.8f);          // de día
        else if (r < 0.62f) Hora = Random.Range(17.4f, 18.7f);    // atardecer
        else if (r < 0.95f) Hora = Random.Range(19.0f, 22.8f);    // clase nocturna
        else Hora = Random.Range(5.0f, 6.0f);                     // madrugada (examen temprano)
        new GameObject("HoraDelDia").AddComponent<HoraDelDia>().Iluminar();
    }

    void Iluminar()
    {
        Light sol = RenderSettings.sun;
        if (sol == null)
            foreach (Light l in FindObjectsByType<Light>())
                if (l.type == LightType.Directional) { sol = l; break; }

        float baseSol = sol != null ? Mathf.Max(0.8f, sol.intensity) : 1f;
        if (sol != null)
        {
            if (!EsDeNoche)
            {
                float k = Mathf.InverseLerp(6f, 18.6f, Hora);
                float elev = Mathf.Sin(k * Mathf.PI) * 68f + 3f;
                float az = Mathf.Lerp(80f, 280f, k);
                sol.transform.rotation = Quaternion.Euler(elev, az, 0f);
                float alto = Mathf.Clamp01((elev - 4f) / 30f);
                sol.color = Color.Lerp(new Color(1f, 0.5f, 0.26f), new Color(1f, 0.96f, 0.9f), alto);
                sol.intensity = baseSol * Mathf.Lerp(0.45f, 1f, alto);
            }
            else
            {
                // Luna
                sol.transform.rotation = Quaternion.Euler(38f, 210f, 0f);
                sol.color = new Color(0.55f, 0.65f, 1f);
                sol.intensity = baseSol * 0.07f;
            }
            sol.shadows = LightShadows.Soft;
        }

        // Ambiente y cielo
        if (EsDeNoche || EsAtardecer)
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            if (EsDeNoche)
            {
                RenderSettings.ambientSkyColor = new Color(0.045f, 0.055f, 0.095f);
                RenderSettings.ambientEquatorColor = new Color(0.03f, 0.033f, 0.05f);
                RenderSettings.ambientGroundColor = new Color(0.012f, 0.012f, 0.016f);
                RenderSettings.reflectionIntensity = 0.12f;
            }
            else
            {
                RenderSettings.ambientSkyColor = new Color(0.42f, 0.34f, 0.38f);
                RenderSettings.ambientEquatorColor = new Color(0.4f, 0.27f, 0.2f);
                RenderSettings.ambientGroundColor = new Color(0.12f, 0.09f, 0.08f);
                RenderSettings.reflectionIntensity = 0.55f;
            }
        }

        Material cielo = RenderSettings.skybox;
        if (cielo != null)
        {
            cielo = new Material(cielo);
            if (cielo.HasProperty("_Exposure")) cielo.SetFloat("_Exposure", EsDeNoche ? 0.04f : EsAtardecer ? 0.75f : cielo.GetFloat("_Exposure"));
            if (cielo.HasProperty("_AtmosphereThickness") && EsAtardecer) cielo.SetFloat("_AtmosphereThickness", 1.7f);
            if (cielo.HasProperty("_SkyTint") && EsDeNoche) cielo.SetColor("_SkyTint", new Color(0.1f, 0.12f, 0.25f));
            if (cielo.HasProperty("_Tint") && EsDeNoche) cielo.SetColor("_Tint", new Color(0.08f, 0.09f, 0.15f));
            RenderSettings.skybox = cielo;
        }
        if (EsDeNoche)
        {
            foreach (Camera c in FindObjectsByType<Camera>())
                if (c.clearFlags == CameraClearFlags.SolidColor) c.backgroundColor = new Color(0.01f, 0.012f, 0.025f);
        }
        DynamicGI.UpdateEnvironment();

        // Luminarias del modelo (ya creadas por ConfiguradorColisionesFICCT): más fuertes y con más alcance
        foreach (Light l in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (l.name != "LuzPuntual_Normal") continue;
            l.intensity *= FactorLucesInteriores;
            l.range *= FactorRangoInteriores;
        }
        Debug.Log($"HoraDelDia: {Texto} ({Momento}).");
        StartCoroutine(Despues());
    }

    IEnumerator Despues()
    {
        // Espera a que exista el campus y el HUD
        yield return new WaitForSeconds(0.5f);
        if (EsDeNoche || EsAtardecer) EncenderPostes();
        yield return new WaitForSeconds(2.5f);
        string texto = EsDeNoche
            ? $"Son las {Texto}: clase nocturna. Si se corta la luz, busca una linterna y enciéndela con [L]."
            : EsAtardecer
                ? $"Son las {Texto}: está oscureciendo. Hay linternas en el edificio: [L] para encenderla."
                : $"Son las {Texto}. En los lugares oscuros hay linternas: [L] para encenderla.";
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(texto, TipoIndicacion.Informativa, 7f);
    }

    static void EncenderPostes()
    {
        int n = 0;
        foreach (Transform t in FindObjectsByType<Transform>())
        {
            if (t.name != "Poste_Lampara" || n >= 40) continue;
            Light l = new GameObject("Luz_Poste").AddComponent<Light>();
            l.transform.SetParent(t, false);
            l.transform.position = t.position + Vector3.down * 0.3f;
            l.transform.rotation = Quaternion.LookRotation(Vector3.down);
            l.type = LightType.Spot;
            l.spotAngle = 120f;
            l.range = 18f;
            l.intensity = EsDeNoche ? 6f : 3f;
            l.color = new Color(1f, 0.78f, 0.5f);
            l.shadows = LightShadows.None;
            Renderer r = t.GetComponent<Renderer>();
            if (r != null)
            {
                Material m = new Material(r.sharedMaterial);
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", new Color(1f, 0.75f, 0.45f) * 3f);
                r.sharedMaterial = m;
            }
            n++;
        }
    }
}
