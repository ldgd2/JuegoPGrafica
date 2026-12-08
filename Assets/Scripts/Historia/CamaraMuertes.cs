using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

/// <summary>
/// Al terminar la emergencia, antes de los resultados: una cámara recorre, en blanco y negro y cámara lenta,
/// el lugar donde murió cada persona y recrea cómo murió. Luego, con un fundido, su retrato con
/// fecha de nacimiento, de fallecimiento y la causa. Al final, un mensaje de cierre.
/// [Espacio]/[Enter] pasa a la siguiente persona, [Esc] salta todo.
/// </summary>
public class CamaraMuertes : MonoBehaviour
{
    public static bool Activa { get; private set; }

    const float Recreacion = 5.5f;   // segundos reales mirando cómo cae
    const float TarjetaVisible = 4.5f;
    const float Fundido = 0.9f;

    Camera cam;
    Camera camaraPrincipal;
    Volume volumen;
    Transform estudio;
    Action alTerminar;
    DatosResultadoSimulacro datos;

    // Estado de dibujo
    float negro;                 // 0..1 cortina negra
    float alphaTarjeta;          // 0..1 tarjeta de la víctima
    float alphaFinal;            // 0..1 mensaje final
    Baja actual;
    RenderTexture retratoActual;
    int indiceActual, totalBajas;
    string[] mensajeFinal;
    bool perfecto;               // todos vivos, todo cumplido: se despide y cierra el juego
    float alphaReinicio;         // "PULSA R PARA REINICIAR"
    float alphaPerfecto;
    bool esperandoReinicio;
    static readonly string[] mensajePerfecto =
    {
        "Todos salieron con vida.",
        "Hiciste todo bien.",
        "Ojalá nunca tengas que hacerlo de verdad.",
    };
    bool saltarUna, saltarTodo;

    /// <summary>Reproduce la secuencia y luego llama a <paramref name="luego"/> (pantalla de resultados).</summary>
    public static void Reproducir(DatosResultadoSimulacro datos, Action luego)
    {
        CamaraMuertes c = new GameObject("CamaraMuertes").AddComponent<CamaraMuertes>();
        c.datos = datos;
        c.alTerminar = luego;
        c.StartCoroutine(c.Secuencia());
    }

    void Update()
    {
        Keyboard k = Keyboard.current;
        if (k == null) return;
        if (k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) saltarUna = true;
        if (k.escapeKey.wasPressedThisFrame) saltarTodo = true;
    }

    IEnumerator Secuencia()
    {
        Activa = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = false;

        List<Baja> bajas = new List<Baja>(RegistroBajas.Bajas);
        totalBajas = bajas.Count;
        PrepararCamara();
        estudio = new GameObject("Estudio_CamaraMuertes").transform;
        mensajeFinal = ArmarMensajeFinal(bajas);

        // Fundido a negro desde el juego.
        yield return Hacia(v => negro = v, 0f, 1f, Fundido);

        for (int i = 0; i < bajas.Count && !saltarTodo; i++)
        {
            indiceActual = i;
            actual = bajas[i];
            saltarUna = false;
            yield return Recrear(actual);
            if (saltarTodo) break;
            yield return MostrarTarjeta(actual, i);
        }

        // Mensaje final
        actual = null;
        alphaTarjeta = 0f;
        negro = 1f;
        Time.timeScale = 1f;
        if (volumen != null) volumen.weight = 0f;
        saltarUna = false;
        saltarTodo = false;
        yield return Hacia(v => alphaFinal = v, 0f, 1f, 1.6f);
        yield return Esperar(4f + mensajeFinal.Length * 1.2f);
        yield return Hacia(v => alphaFinal = v, 1f, 0f, 1f);
        saltarTodo = false;

        perfecto = datos.FueExitoso && bajas.Count == 0 && datos.MisionesCumplidas >= datos.TotalMisiones;
        if (perfecto)
        {
            // Un último mensaje, todo a negro y el juego se cierra.
            yield return Hacia(v => alphaPerfecto = v, 0f, 1f, 2.2f);
            yield return Esperar(7f);
            yield return Hacia(v => alphaPerfecto = v, 1f, 0f, 2.5f);
            yield return new WaitForSecondsRealtime(1.5f);
            Salir();
            yield break;
        }

        // Sin resumen: solo la invitación a intentarlo otra vez.
        esperandoReinicio = true;
        yield return Hacia(v => alphaReinicio = v, 0f, 1f, 1.5f);
        while (Keyboard.current == null || !Keyboard.current.rKey.wasPressedThisFrame)
        {
            yield return null;
        }
        yield return Hacia(v => alphaReinicio = v, 1f, 0f, 0.4f);
        Time.timeScale = 1f;
        Activa = false;
        UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
    }

    static void Salir()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ─────────────────────────────── Recreación ───────────────────────────────

    IEnumerator Recrear(Baja b)
    {
        bool sinLugar = b.Posicion == Vector3.zero;
        if (sinLugar)
        {
            yield break; // no sabemos dónde fue: solo la tarjeta
        }

        // Escondemos el cuerpo real y ponemos un "actor" de pie donde estaba.
        List<Renderer> ocultos = new List<Renderer>();
        if (b.Cuerpo != null)
        {
            foreach (Renderer r in b.Cuerpo.GetComponentsInChildren<Renderer>())
            {
                if (r.enabled) { r.enabled = false; ocultos.Add(r); }
            }
        }

        PersonaAnimada actor = PersonaAnimada.Construir(null, b);
        if (actor != null)
        {
            actor.transform.SetPositionAndRotation(SueloBajo(b.Posicion), Quaternion.Euler(0f, b.Orientacion, 0f));
            foreach (Collider c in actor.GetComponentsInChildren<Collider>()) c.enabled = false;
        }

        // Cámara: orbita lenta alrededor del lugar, sin atravesar paredes.
        float yaw = b.Orientacion + 140f;
        Vector3 foco = b.Posicion + Vector3.up * 1.0f;
        if (volumen != null) volumen.weight = 1f;
        Time.timeScale = 1f;
        ColocarCamara(foco, yaw, 3.4f);
        yield return Hacia(v => negro = v, 1f, 0f, Fundido * 0.8f);

        float t = 0f;
        bool murio = false;
        while (t < Recreacion && !saltarUna && !saltarTodo)
        {
            float dt = Time.unscaledDeltaTime;
            t += dt;
            if (!murio && t > 0.9f)
            {
                murio = true;
                Time.timeScale = 0.35f; // cámara lenta
                if (actor != null) actor.Morir();
            }
            yaw += dt * 9f;
            float dist = Mathf.Lerp(3.4f, 2.3f, t / Recreacion);
            foco = Vector3.Lerp(foco, b.Posicion + Vector3.up * (murio ? 0.45f : 1.0f), dt * 0.8f);
            ColocarCamara(foco, yaw, dist);
            yield return null;
        }

        yield return Hacia(v => negro = v, negro, 1f, Fundido);
        Time.timeScale = 1f;
        if (actor != null) Destroy(actor.gameObject);
        foreach (Renderer r in ocultos) if (r != null) r.enabled = true;
    }

    IEnumerator MostrarTarjeta(Baja b, int i)
    {
        retratoActual = MemorialBajas.Retrato(estudio, b, 200 + i);
        saltarUna = false;
        yield return Hacia(v => alphaTarjeta = v, 0f, 1f, Fundido * 1.4f);
        yield return Esperar(TarjetaVisible);
        yield return Hacia(v => alphaTarjeta = v, 1f, 0f, Fundido);
        saltarUna = false;
    }

    static Vector3 SueloBajo(Vector3 p)
    {
        if (Physics.Raycast(p + Vector3.up * 0.8f, Vector3.down, out RaycastHit hit, 3f, ~0, QueryTriggerInteraction.Ignore))
        {
            return hit.point;
        }
        return p;
    }

    void ColocarCamara(Vector3 foco, float yaw, float distancia)
    {
        Vector3 dir = Quaternion.Euler(22f, yaw, 0f) * Vector3.back;
        float d = distancia;
        if (Physics.SphereCast(foco, 0.2f, dir, out RaycastHit hit, distancia, ~0, QueryTriggerInteraction.Ignore))
        {
            d = Mathf.Max(0.6f, hit.distance - 0.1f);
        }
        cam.transform.position = foco + dir * d;
        cam.transform.rotation = Quaternion.LookRotation(foco - cam.transform.position);
    }

    // ─────────────────────────────── Utilidades ───────────────────────────────

    IEnumerator Hacia(Action<float> poner, float desde, float hasta, float dur)
    {
        float t = 0f;
        while (t < dur)
        {
            if (saltarTodo) break;
            t += Time.unscaledDeltaTime;
            poner(Mathf.Lerp(desde, hasta, Mathf.SmoothStep(0f, 1f, t / dur)));
            yield return null;
        }
        poner(hasta);
    }

    IEnumerator Esperar(float dur)
    {
        float t = 0f;
        saltarUna = false;
        while (t < dur && !saltarUna && !saltarTodo)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        saltarUna = false;
    }

    void PrepararCamara()
    {
        camaraPrincipal = Camera.main;
        cam = new GameObject("Cam_Muertes").AddComponent<Camera>();
        cam.depth = 90f;
        cam.fieldOfView = 50f;
        cam.nearClipPlane = 0.05f;
        if (camaraPrincipal != null)
        {
            cam.transform.SetPositionAndRotation(camaraPrincipal.transform.position, camaraPrincipal.transform.rotation);
            camaraPrincipal.enabled = false;
        }
        UniversalAdditionalCameraData datosCam = cam.GetUniversalAdditionalCameraData();
        if (datosCam != null) datosCam.renderPostProcessing = true;

        volumen = new GameObject("Volumen_CamaraMuertes").AddComponent<Volume>();
        volumen.isGlobal = true;
        volumen.priority = 600f;
        VolumeProfile perfil = ScriptableObject.CreateInstance<VolumeProfile>();
        ColorAdjustments color = perfil.Add<ColorAdjustments>(true);
        color.saturation.Override(-100f);
        color.contrast.Override(25f);
        color.postExposure.Override(-0.2f);
        Vignette vineta = perfil.Add<Vignette>(true);
        vineta.intensity.Override(0.55f);
        vineta.smoothness.Override(0.6f);
        FilmGrain grano = perfil.Add<FilmGrain>(true);
        grano.intensity.Override(0.35f);
        volumen.profile = perfil;
        volumen.weight = 0f;
    }

    string[] ArmarMensajeFinal(List<Baja> bajas)
    {
        bool murioJugador = bajas.Exists(b => b.ControladaPorJugador);
        int salieron = datos.TotalPersonasEvacuadas;
        int total = datos.TotalPersonasEdificio;

        List<string> l = new List<string> { "En un accidente no hay misión fallida." };
        l.Add("Se sobrevive con lo que tienes.");
        if (bajas.Count == 0) l.Add("Esta vez no murió nadie. Tuviste suerte… y la suerte no se entrena.");
        else if (murioJugador) l.Add("No todos tuvieron tiempo. Algunos, ni siquiera una oportunidad.");
        else l.Add("Tuviste suerte. " + (bajas.Count == 1 ? "Alguien más no la tuvo." : $"{bajas.Count} personas no la tuvieron."));
        if (total > 0) l.Add($"Salieron con vida {salieron} de {total} personas.");
        l.Add("Conoce tus salidas. Practica el simulacro. Ayuda a quien tengas al lado.");
        return l.ToArray();
    }

    void Terminar()
    {
        Time.timeScale = 1f;
        if (cam != null) Destroy(cam.gameObject);
        if (volumen != null) Destroy(volumen.gameObject);
        if (estudio != null) Destroy(estudio.gameObject);
        if (camaraPrincipal != null) camaraPrincipal.enabled = true;
        Activa = false;
        Cursor.visible = true;
        alTerminar?.Invoke();
        Destroy(gameObject);
    }

    void OnDestroy()
    {
        Activa = false;
    }

    // ─────────────────────────────── Dibujo ───────────────────────────────

    void OnGUI()
    {
        EscalaUI.Aplicar();
        GUI.depth = -100;
        float W = EscalaUI.Ancho, H = EscalaUI.Alto;
        Color antes = GUI.color;

        // Franjas de cine y cortina negra
        GUI.color = Color.black;
        GUI.DrawTexture(new Rect(0, 0, W, H * 0.09f), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(0, H * 0.91f, W, H * 0.09f), Texture2D.whiteTexture);
        if (negro > 0.001f)
        {
            GUI.color = new Color(0, 0, 0, negro);
            GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture);
        }
        GUI.color = antes;

        if (actual != null && alphaTarjeta <= 0.001f && negro < 0.99f)
        {
            // Rótulo discreto durante la recreación
            string lugar = $"{indiceActual + 1} / {totalBajas}";
            EstiloHUD.Etiqueta(new Rect(40f, H * 0.91f + 10f, 400f, 30f), $"<b>{actual.Nombre}</b>   <color=#aaaaaa>{lugar}</color>",
                EstiloHUD.Estilo(20), new Color(1, 1, 1, 1f - negro));
            EstiloHUD.Etiqueta(new Rect(W - 440f, H * 0.91f + 10f, 400f, 30f), Mayus(actual.Causa), EstiloHUD.Estilo(16, FontStyle.Italic, TextAnchor.MiddleRight),
                new Color(0.85f, 0.85f, 0.85f, 1f - negro));
        }

        if (actual != null && alphaTarjeta > 0.001f) DibujarTarjeta(W, H, actual, alphaTarjeta);
        if (alphaFinal > 0.001f) DibujarFinal(W, H, alphaFinal);
        if (alphaPerfecto > 0.001f) DibujarPerfecto(W, H, alphaPerfecto);
        if (alphaReinicio > 0.001f) DibujarReinicio(W, H, alphaReinicio);

        if (alphaFinal < 0.5f && !esperandoReinicio && !perfecto)
        {
            Color c = GUI.color;
            GUI.color = new Color(1, 1, 1, 0.75f);
            EstiloHUD.TextoConTeclas(W - 360f, 30f, "[Espacio] Siguiente   [Esc] Saltar", 13, EstiloHUD.TextoTenue);
            GUI.color = c;
        }
        GUI.color = antes;
    }

    void DibujarTarjeta(float W, float H, Baja b, float a)
    {
        Color antes = GUI.color;
        float ancho = 820f, alto = 400f;
        Rect r = new Rect(W * 0.5f - ancho * 0.5f, H * 0.5f - alto * 0.5f + (1f - a) * 14f, ancho, alto);
        GUI.color = new Color(1, 1, 1, a);

        Rect foto = new Rect(r.x + 20f, r.y + 20f, 288f, 360f);
        EstiloHUD.Panel(new Rect(foto.x - 6f, foto.y - 6f, foto.width + 12f, foto.height + 12f), new Color(0.85f, 0.83f, 0.78f, a));
        if (retratoActual != null) GUI.DrawTexture(foto, retratoActual, ScaleMode.ScaleAndCrop);

        float x = foto.xMax + 40f;
        float w = r.xMax - x;
        EstiloHUD.Etiqueta(new Rect(x, r.y + 40f, w, 22f), b.ControladaPorJugador ? "LA CONTROLABAS TÚ" : (b.Rol ?? "").ToUpper(),
            EstiloHUD.Estilo(13, FontStyle.Bold), new Color(0.7f, 0.7f, 0.7f, a));
        GUIStyle nombre = EstiloHUD.Estilo(34, FontStyle.Bold);
        nombre.wordWrap = true;
        EstiloHUD.Etiqueta(new Rect(x, r.y + 64f, w, 90f), b.Nombre, nombre, new Color(1, 1, 1, a));
        nombre.wordWrap = false;

        GUI.color = new Color(1, 1, 1, 0.35f * a);
        GUI.DrawTexture(new Rect(x, r.y + 170f, w - 20f, 1f), Texture2D.whiteTexture);
        GUI.color = new Color(1, 1, 1, a);

        int edad = b.Fallecimiento.Year - b.Nacimiento.Year - (b.Fallecimiento.DayOfYear < b.Nacimiento.DayOfYear ? 1 : 0);
        EstiloHUD.Etiqueta(new Rect(x, r.y + 186f, w, 30f),
            $"✶ {IdentidadPersona.Fecha(b.Nacimiento)}     ✝ {IdentidadPersona.Fecha(b.Fallecimiento)}", EstiloHUD.Estilo(20), new Color(0.92f, 0.92f, 0.9f, a));
        EstiloHUD.Etiqueta(new Rect(x, r.y + 218f, w, 24f), $"{edad} años", EstiloHUD.Estilo(15), new Color(0.7f, 0.7f, 0.7f, a));

        GUIStyle causa = EstiloHUD.Estilo(19, FontStyle.Italic);
        causa.wordWrap = true;
        EstiloHUD.Etiqueta(new Rect(x, r.y + 262f, w - 20f, 90f), Mayus(b.Causa) + ".", causa, new Color(0.95f, 0.85f, 0.75f, a));
        causa.wordWrap = false;

        GUI.color = antes;
    }

    void DibujarFinal(float W, float H, float a)
    {
        float y = H * 0.5f - mensajeFinal.Length * 26f;
        for (int i = 0; i < mensajeFinal.Length; i++)
        {
            // Cada línea aparece un poco después de la anterior.
            float ai = Mathf.Clamp01(a * (mensajeFinal.Length + 1) - i);
            bool titulo = i < 2;
            GUIStyle s = EstiloHUD.Estilo(titulo ? 34 : 20, titulo ? FontStyle.Bold : FontStyle.Italic, TextAnchor.MiddleCenter);
            Color c = titulo ? new Color(1, 1, 1, ai) : new Color(0.78f, 0.78f, 0.76f, ai);
            EstiloHUD.Etiqueta(new Rect(0, y, W, 46f), mensajeFinal[i], s, c);
            y += titulo ? 52f : 40f;
            if (i == 1) y += 18f;
        }
    }

    void DibujarPerfecto(float W, float H, float a)
    {
        float y = H * 0.5f - mensajePerfecto.Length * 30f;
        for (int i = 0; i < mensajePerfecto.Length; i++)
        {
            float ai = Mathf.Clamp01(a * (mensajePerfecto.Length + 1) - i);
            GUIStyle s = EstiloHUD.Estilo(i == 0 ? 40 : 26, i == 0 ? FontStyle.Bold : FontStyle.Italic, TextAnchor.MiddleCenter);
            EstiloHUD.Etiqueta(new Rect(0, y, W, 56f), mensajePerfecto[i], s, new Color(1f, 1f, 1f, ai));
            y += i == 0 ? 70f : 48f;
        }
    }

    /// <summary>"PULSA R PARA REINICIAR" ondulando letra por letra y parpadeando lento.</summary>
    void DibujarReinicio(float W, float H, float a)
    {
        const string texto = "PULSA  R  PARA  REINICIAR";
        float t = Time.unscaledTime;
        float parpadeo = Mathf.Lerp(0.25f, 1f, 0.5f + 0.5f * Mathf.Sin(t * 1.7f));
        GUIStyle s = EstiloHUD.Estilo(54, FontStyle.Bold, TextAnchor.MiddleCenter);

        float total = 0f;
        float[] anchos = new float[texto.Length];
        for (int i = 0; i < texto.Length; i++)
        {
            anchos[i] = texto[i] == ' ' ? 14f : s.CalcSize(new GUIContent(texto[i].ToString())).x;
            total += anchos[i];
        }

        float x = W * 0.5f - total * 0.5f;
        float yBase = H * 0.5f - 35f;
        Color antes = GUI.color;
        for (int i = 0; i < texto.Length; i++)
        {
            if (texto[i] != ' ')
            {
                float ola = Mathf.Sin(t * 2.6f - i * 0.42f);
                Rect r = new Rect(x - 10f, yBase + ola * 12f, anchos[i] + 20f, 70f);
                bool esR = texto[i] == 'R' && i == 7;
                // Sombra de color desplazada que también ondula
                Color sombra = Color.Lerp(new Color(1f, 0.2f, 0.6f), new Color(0.2f, 0.9f, 1f), 0.5f + 0.5f * Mathf.Sin(t * 0.9f + i * 0.3f));
                GUI.color = new Color(sombra.r, sombra.g, sombra.b, a * parpadeo * 0.85f);
                GUI.Label(new Rect(r.x + 4f, r.y + 4f, r.width, r.height), texto[i].ToString(), s);
                GUI.color = esR ? new Color(1f, 0.85f, 0.3f, a * parpadeo) : new Color(1f, 1f, 1f, a * parpadeo);
                GUI.Label(r, texto[i].ToString(), s);
            }
            x += anchos[i];
        }
        GUI.color = antes;
    }

    static string Mayus(string s) => string.IsNullOrEmpty(s) ? "" : char.ToUpper(s[0]) + s.Substring(1);
}
