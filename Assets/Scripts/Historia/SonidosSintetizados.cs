using UnityEngine;

/// <summary>
/// Genera por código los sonidos de la catástrofe (no requiere archivos de audio):
/// retumbo, explosión, sirena de alarma y crujido estructural.
/// </summary>
public static class SonidosSintetizados
{
    const int Frecuencia = 44100;

    public static AudioClip Retumbo(float segundos = 3f)
    {
        int n = Mathf.RoundToInt(segundos * Frecuencia);
        float[] datos = new float[n];
        float filtro = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / n;
            float ruido = Random.Range(-1f, 1f);
            filtro += (ruido - filtro) * 0.01f; // paso bajo fuerte → grave
            float envolvente = Mathf.Sin(t * Mathf.PI) * (0.7f + 0.3f * Mathf.Sin(t * 40f));
            datos[i] = filtro * 9f * envolvente;
        }
        return Crear("Retumbo", datos);
    }

    public static AudioClip Explosion(float segundos = 3.5f)
    {
        int n = Mathf.RoundToInt(segundos * Frecuencia);
        float[] datos = new float[n];
        float grave = 0f, medio = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Frecuencia;
            float ruido = Random.Range(-1f, 1f);
            grave += (ruido - grave) * 0.02f;
            medio += (ruido - medio) * 0.25f;
            float ataque = Mathf.Clamp01(t / 0.01f);
            float caida = Mathf.Exp(-t * 1.6f);
            float chasquido = Mathf.Exp(-t * 18f);
            datos[i] = Mathf.Clamp((grave * 6f + medio * 1.2f * chasquido) * ataque * caida, -1f, 1f);
        }
        return Crear("Explosion", datos);
    }

    /// <summary>Sirena de dos tonos en bucle.</summary>
    public static AudioClip Sirena()
    {
        float segundos = 1.6f;
        int n = Mathf.RoundToInt(segundos * Frecuencia);
        float[] datos = new float[n];
        float fase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Frecuencia;
            float f = t < segundos * 0.5f ? 880f : 660f;
            fase += 2f * Mathf.PI * f / Frecuencia;
            float onda = Mathf.Sign(Mathf.Sin(fase)) * 0.25f + Mathf.Sin(fase) * 0.25f;
            datos[i] = onda * 0.5f;
        }
        return Crear("Sirena", datos);
    }

    public static AudioClip Crujido(float segundos = 1.2f)
    {
        int n = Mathf.RoundToInt(segundos * Frecuencia);
        float[] datos = new float[n];
        float filtro = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / n;
            float pulso = Random.value < 0.004f ? Random.Range(-1f, 1f) : 0f;
            filtro += (Random.Range(-1f, 1f) * 0.3f + pulso * 4f - filtro) * 0.08f;
            datos[i] = Mathf.Clamp(filtro * 3f * (1f - t), -1f, 1f);
        }
        return Crear("Crujido", datos);
    }

    static AudioClip Crear(string nombre, float[] datos)
    {
        AudioClip clip = AudioClip.Create(nombre, datos.Length, 1, Frecuencia, false);
        clip.SetData(datos, 0);
        return clip;
    }
}
