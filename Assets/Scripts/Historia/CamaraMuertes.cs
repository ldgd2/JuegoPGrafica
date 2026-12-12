using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

/// <summary>
/// Al terminar la emergencia, antes de los resultados: una cámara recorre, en blanco y negro y cámara lenta,
/// el lugar donde murió cada persona y recrea cómo murió. Luego, con un fundido, su retrato con
/// fecha de nacimiento, de fallecimiento y la causa. Al final, un mensaje de cierre.
/// [Espacio]/[Enter] pasa a la siguiente persona, [Esc] salta todo.
/// </summary>
public class CamaraMuertes : MonoBehaviour
{
    public static bool Activa { get; private set; }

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

        // Resultados del simulacro (tiempo, personas salvadas, misiones, éxito o fracaso) + reiniciar con R.
        esperandoReinicio = true;
        yield return Hacia(v => alphaReinicio = v, 0f, 1f, 1.5f);
        float mirando = 0f;
        while (Keyboard.current == null || !Keyboard.current.rKey.wasPressedThisFrame)
        {
            mirando += Time.unscaledDeltaTime;
            if (perfecto && mirando > 12f) break;   // todo perfecto: tras ver los resultados, la despedida
            yield return null;
        }
        if (!perfecto || mirando <= 12f)
        {
            yield return Hacia(v => alphaReinicio = v, 1f, 0f, 0.4f);
            Time.timeScale = 1f;
            Activa = false;
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
            yield break;
        }
        yield return Hacia(v => alphaReinicio = v, 1f, 0f, 1f);
        esperandoReinicio = false;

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

        List<GameObject> efectos = new List<GameObject>();
        Vector3 suelo = SueloBajo(b.Posicion);
        float orientacion = b.Orientacion;
        if (b.MatadoPorJugador && b.PosicionAtacante != Vector3.zero)
        {
            // La víctima miraba a quien la atacó.
            Vector3 haciaAtacante = b.PosicionAtacante - suelo; haciaAtacante.y = 0f;
            if (haciaAtacante.sqrMagnitude > 0.01f) orientacion = Quaternion.LookRotation(haciaAtacante).eulerAngles.y;
        }
        // El actor va dentro de un "soporte": así conserva el giro de 180° del modelo (antes se lo veía de espaldas).
        Transform soporte = new GameObject("Recreacion_Actor").transform;
        soporte.SetPositionAndRotation(suelo, Quaternion.Euler(0f, orientacion, 0f));
        efectos.Add(soporte.gameObject);
        IluminarEscena(b, soporte);
        PersonaAnimada actor = PersonaAnimada.Construir(soporte, b);
        if (actor != null) foreach (Collider c in actor.GetComponentsInChildren<Collider>()) c.enabled = false;

        if (volumen != null) volumen.weight = 1f;
        Time.timeScale = 1f;

        if (actor == null)
            yield return RecrearGenerica(b, null, soporte, orientacion, efectos);
        else if (b.TipoCausa == TipoDano.Caida)
            yield return RecrearCaida(b, actor, soporte, orientacion, efectos);
        else if (b.TipoCausa == TipoDano.Fuego && !b.MatadoPorJugador)
            yield return RecrearQuemado(b, actor, soporte, orientacion, efectos);
        else if (b.MatadoPorJugador && b.Asesino != null)
            yield return RecrearAtaque(b, actor, soporte, orientacion, efectos);
        else
            yield return RecrearGenerica(b, actor, soporte, orientacion, efectos);

        Time.timeScale = 1f;
        foreach (GameObject e in efectos) if (e != null) Destroy(e);
        foreach (Renderer r in ocultos) if (r != null) r.enabled = true;
    }

    /// <summary>
    /// Iluminación de cine para cada muerte: luz principal dura desde arriba y adelante (con sombras), un contraluz
    /// frío que recorta la silueta y un acento según cómo murió (fuego naranja que tiembla, chispazos azules,
    /// humo gris y apagado, la luna sobre quien cayó…). Todo se mueve con la persona.
    /// </summary>
    static void IluminarEscena(Baja b, Transform soporte)
    {
        Vector3 pecho = new Vector3(0f, 1.1f, 0f);
        Light Luz(string n, Vector3 local, LightType tipo, Color c, float intensidad, float rango, float angulo, bool sombras)
        {
            Light l = new GameObject("Recreacion_" + n).AddComponent<Light>();
            l.transform.SetParent(soporte, false);
            l.transform.localPosition = local;
            l.transform.localRotation = Quaternion.LookRotation(pecho - local);
            l.type = tipo;
            l.color = c;
            l.intensity = intensidad;
            l.range = rango;
            if (tipo == LightType.Spot) { l.spotAngle = angulo; l.innerSpotAngle = angulo * 0.45f; }
            l.shadows = sombras ? LightShadows.Soft : LightShadows.None;
            if (sombras) l.shadowStrength = 0.95f;
            return l;
        }

        Color calida = new Color(1f, 0.93f, 0.82f), fria = new Color(0.55f, 0.68f, 1f);
        float principal = 26f, contra = 16f;
        Color cPrincipal = calida;
        switch (b.TipoCausa)
        {
            case TipoDano.Humo:
            case TipoDano.Asfixia:
                principal = 14f; contra = 9f; cPrincipal = new Color(0.85f, 0.85f, 0.82f); break;   // apagado, gris
            case TipoDano.Caida:
                cPrincipal = new Color(0.8f, 0.86f, 1f); break;                                     // luz fría, cenital
            case TipoDano.Infarto:
                principal = 20f; break;
        }

        // Principal: desde arriba, adelante y a un costado (la cara bien iluminada, sombras duras)
        Luz("Principal", new Vector3(1.3f, 3.4f, 2.2f), LightType.Spot, cPrincipal, principal, 12f, 44f, true);
        // Contraluz: detrás y arriba, recorta la silueta
        Luz("Contraluz", new Vector3(-0.9f, 2.8f, -2.4f), LightType.Spot, fria, contra, 10f, 50f, false);
        // Relleno muy suave del otro lado (que la sombra no quede negra del todo)
        Luz("Relleno", new Vector3(-2.2f, 1.4f, 1.6f), LightType.Point, fria, 0.7f, 6f, 0f, false);

        // Acento según la causa
        switch (b.TipoCausa)
        {
            case TipoDano.Fuego:
                Luz("Fuego", new Vector3(0.4f, 0.4f, 0.6f), LightType.Point, new Color(1f, 0.45f, 0.12f), 6f, 7f, 0f, true)
                    .gameObject.AddComponent<LuzTemblorosa>().Configurar(6f, 0.45f, 9f);
                break;
            case TipoDano.Electrico:
                Luz("Chispas", new Vector3(0.6f, 0.8f, 0.5f), LightType.Point, new Color(0.6f, 0.8f, 1f), 9f, 6f, 0f, true)
                    .gameObject.AddComponent<LuzTemblorosa>().Configurar(9f, 1f, 22f);
                break;
            case TipoDano.Humo:
            case TipoDano.Asfixia:
                Luz("Penumbra", new Vector3(0f, 2.5f, 0f), LightType.Point, new Color(0.7f, 0.7f, 0.68f), 1.2f, 5f, 0f, false);
                break;
            case TipoDano.Derrumbe:
            case TipoDano.Pisoteo:
                Luz("Polvo", new Vector3(0.8f, 2.2f, -0.6f), LightType.Point, new Color(1f, 0.8f, 0.55f), 2.5f, 6f, 0f, false)
                    .gameObject.AddComponent<LuzTemblorosa>().Configurar(2.5f, 0.25f, 3f);
                break;
            default:
                if (b.MatadoPorJugador)   // tú lo hiciste: una luz roja, casi imperceptible
                    Luz("Culpa", new Vector3(0f, 0.3f, -1.4f), LightType.Point, new Color(1f, 0.15f, 0.1f), 2.2f, 4f, 0f, false);
                break;
        }
    }

    /// <summary>Cámara frente a la persona (para ver su cara), un poco hacia un costado.</summary>
    void CamaraDeFrente(Vector3 foco, float orientacion, float lateral, float distancia)
    {
        ColocarCamara(foco, orientacion + 180f + lateral, distancia);
    }

    bool Saltar => saltarUna || saltarTodo;

    static readonly Dictionary<Transform, Transform> huesos = new Dictionary<Transform, Transform>();
    /// <summary>Busca un hueso por nombre (con caché).</summary>
    static Transform Hueso(Transform raiz, string nombre)
    {
        if (huesos.TryGetValue(raiz, out Transform h) && h != null) return h;
        foreach (Transform t in raiz.GetComponentsInChildren<Transform>())
            if (t.name == nombre || t.name.EndsWith(":" + nombre)) { huesos[raiz] = t; return t; }
        return null;
    }

    // ── Muerte "en el lugar": cada causa con su animación y su contexto
    IEnumerator RecrearGenerica(Baja b, PersonaAnimada actor, Transform soporte, float orientacion, List<GameObject> efectos)
    {
        TipoDano causa = b.TipoCausa;
        Vector3 adelante = Quaternion.Euler(0f, orientacion, 0f) * Vector3.forward;
        Vector3 foco = soporte.position + Vector3.up * 1.35f;
        float lateral = 35f;
        CamaraDeFrente(foco, orientacion, lateral, 3.2f);

        Light chispa = null;
        List<(Transform t, Vector3 v)> corredores = null;
        if (actor != null)
        {
            if (causa == TipoDano.Humo || causa == TipoDano.Asfixia) efectos.Add(EfectoHumo(soporte));
            if (causa == TipoDano.Electrico) { GameObject ch = EfectoChispas(soporte); efectos.Add(ch); chispa = ch.GetComponentInChildren<Light>(); }
            if (causa == TipoDano.Pisoteo) corredores = Estampida(soporte, adelante, efectos);
        }
        yield return Hacia(v => negro = v, 1f, 0f, Fundido * 0.8f);

        float durAnim = actor != null ? actor.DuracionMuerte(causa, b.Arma) : 2f;
        float lento = durAnim > 3f ? 0.65f : 0.4f;
        float total = Mathf.Clamp(1.0f + durAnim / lento + 1.2f, 4.5f, 11f);
        float t = 0f;
        bool murio = false;
        while (t < total && !Saltar)
        {
            float dt = Time.unscaledDeltaTime;
            t += dt;
            if (!murio && t > 0.9f)
            {
                murio = true;
                Time.timeScale = lento;
                if (actor != null)
                {
                    actor.Morir(causa, b.Arma);
                    if (causa == TipoDano.Derrumbe) efectos.AddRange(EscombrosQueCaen(soporte));
                }
            }
            if (chispa != null)
            {
                chispa.intensity = Random.value < 0.25f ? Random.Range(5f, 10f) : Mathf.MoveTowards(chispa.intensity, 0f, dt * 60f);
                if (Random.value < dt * 3f) AudioSource.PlayClipAtPoint(SonidosSintetizados.Chispazo(), soporte.position + Vector3.up, 0.7f);
            }
            if (corredores != null)
            {
                foreach (var c in corredores) if (c.t != null) c.t.position += c.v * Time.deltaTime;
            }
            // Cuando ya está en el piso, la cámara baja hacia su cara.
            bool enElPiso = murio && (t - 0.9f) * lento > durAnim * 0.6f;
            Transform cabeza = actor != null ? Hueso(actor.transform, "Head") : null;
            Vector3 objetivo = enElPiso ? (cabeza != null ? cabeza.position + Vector3.up * 0.15f : soporte.position + Vector3.up * 0.3f) : soporte.position + Vector3.up * 1.35f;
            foco = Vector3.Lerp(foco, objetivo, dt * 0.9f);
            lateral = Mathf.Lerp(35f, 15f, t / total);
            CamaraDeFrente(foco, orientacion, lateral, Mathf.Lerp(3.2f, 2.3f, t / total));
            yield return null;
        }
        yield return Hacia(v => negro = v, negro, 1f, Fundido);
    }

    // ── Caída: se lo ve caer desde la altura real y, al tocar el piso, corte a negro.
    IEnumerator RecrearCaida(Baja b, PersonaAnimada actor, Transform soporte, float orientacion, List<GameObject> efectos)
    {
        Vector3 suelo = soporte.position;
        float altura = Mathf.Max(b.AlturaCaida, Caidas.AlturaMortal);   // nadie muere "por caída" por tropezar
        // Sin atravesar el techo de donde cayó
        if (Physics.Raycast(suelo + Vector3.up * 0.4f, Vector3.up, out RaycastHit techo, altura + 2.5f, ~0, QueryTriggerInteraction.Ignore))
            altura = Mathf.Min(altura, Mathf.Max(2.5f, techo.distance - 1.2f));

        Vector3 adelante = Quaternion.Euler(0f, orientacion, 0f) * Vector3.forward;
        Vector3 lado = Vector3.Cross(Vector3.up, adelante);
        // Cámara abajo, de frente y a un costado, mirando hacia arriba a quien cae
        Vector3 posCam = suelo + Vector3.up * 0.7f + (adelante * 0.8f + lado * 0.6f).normalized * 3.2f;
        if (Physics.Linecast(suelo + Vector3.up * 0.7f, posCam, out RaycastHit muro, ~0, QueryTriggerInteraction.Ignore))
            posCam = Vector3.Lerp(suelo + Vector3.up * 0.7f, muro.point, 0.85f);

        // Cómo cae: hecho bolita, cubriéndose la cabeza o manoteando. El cuerpo gira sobre su centro
        // (no sobre los pies) y da vueltas en el aire como un muñeco.
        int estilo = UnityEngine.Random.Range(0, 3);
        string clip = estilo == 0 ? "Cayendo_Bolita" : estilo == 1 ? "Cayendo_Cubrirse" : "Cayendo";
        if (!actor.Tiene(clip)) clip = "Cayendo";
        float vueltas = estilo == 0 ? UnityEngine.Random.Range(200f, 300f) : estilo == 1 ? UnityEngine.Random.Range(90f, 150f) : UnityEngine.Random.Range(40f, 90f);
        float echado = estilo == 1 ? 75f : estilo == 0 ? 20f : 45f;   // cuánto va acostado en el aire
        Vector3 ejeGiro = (lado * (UnityEngine.Random.value < 0.5f ? 1f : -1f) + adelante * UnityEngine.Random.Range(-0.4f, 0.4f)).normalized;
        Vector3 ejeTambaleo = adelante;

        Transform giro = new GameObject("Recreacion_Giro").transform;
        giro.SetParent(soporte, false);
        giro.localPosition = Vector3.up * 0.9f;
        actor.transform.SetParent(giro, true);

        soporte.position = suelo + Vector3.up * altura;
        actor.Bucle(clip, estilo == 0 ? 0.6f : 0.9f);
        giro.rotation = Quaternion.AngleAxis(echado * 0.3f, ejeGiro) * soporte.rotation;

        cam.transform.position = posCam;
        cam.transform.rotation = Quaternion.LookRotation(soporte.position + Vector3.up - posCam);
        yield return Hacia(v => negro = v, 1f, 0f, Fundido * 0.6f);

        // Suspenso: un instante arriba (ya perdiendo el equilibrio), luego la caída (cámara algo lenta).
        float espera = 0f;
        while (espera < 0.7f && !Saltar)
        {
            espera += Time.unscaledDeltaTime;
            giro.rotation = Quaternion.AngleAxis(Mathf.Lerp(echado * 0.3f, echado * 0.6f, espera / 0.7f), ejeGiro) * soporte.rotation;
            yield return null;
        }
        Time.timeScale = 0.55f;
        float y = altura, v = 0f, angulo = echado * 0.6f, t = 0f;
        while (y > 0f && !Saltar)
        {
            float dt = Time.deltaTime;
            t += dt;
            v += 9.81f * dt;
            y = Mathf.Max(0f, y - v * dt);
            soporte.position = suelo + Vector3.up * y;
            angulo += vueltas * dt;
            float tambaleo = Mathf.Sin(t * 7f) * 12f;
            giro.rotation = Quaternion.AngleAxis(tambaleo, ejeTambaleo) * Quaternion.AngleAxis(angulo, ejeGiro) * soporte.rotation;
            Quaternion mira = Quaternion.LookRotation(giro.position - cam.transform.position);
            cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, mira, Time.unscaledDeltaTime * 6f);
            yield return null;
        }
        // ¡Zas! Negro en el instante del impacto.
        negro = 1f;
        Time.timeScale = 1f;
        EfectosEstructura.SonidoGolpe(cam.transform.position, 1f);
        actor.Morir(TipoDano.Caida, null);
        float silencio = 0f;
        while (silencio < 1.1f && !saltarTodo) { silencio += Time.unscaledDeltaTime; yield return null; }
    }

    // ── Quemado: corre envuelto en llamas, agonizando, hasta que cae.
    IEnumerator RecrearQuemado(Baja b, PersonaAnimada actor, Transform soporte, float orientacion, List<GameObject> efectos)
    {
        Vector3 fin = soporte.position;
        Vector3 adelante = Quaternion.Euler(0f, orientacion, 0f) * Vector3.forward;
        float recorrido = 4.5f;
        if (Physics.SphereCast(fin + Vector3.up * 1f, 0.3f, -adelante, out RaycastHit hit, 5f, ~0, QueryTriggerInteraction.Ignore))
            recorrido = Mathf.Max(0f, hit.distance - 0.6f);
        Vector3 inicio = fin - adelante * recorrido;
        soporte.position = SueloBajo(inicio + Vector3.up * 0.5f);
        efectos.Add(EfectoLlamas(soporte));
        if (recorrido > 0.8f) actor.Bucle("Correr_Ardiendo", 1.1f);

        Vector3 foco = soporte.position + Vector3.up * 1.2f;
        CamaraDeFrente(foco, orientacion, 50f, 4f);
        yield return Hacia(v => negro = v, 1f, 0f, Fundido * 0.6f);

        Time.timeScale = 0.7f;
        const float rapidez = 2.6f;
        float avanzado = 0f;
        while (avanzado < recorrido && !Saltar)
        {
            float paso = rapidez * Time.deltaTime;
            avanzado += paso;
            Vector3 p = Vector3.Lerp(inicio, fin, Mathf.Clamp01(avanzado / Mathf.Max(0.01f, recorrido)));
            soporte.position = new Vector3(p.x, Mathf.Lerp(soporte.position.y, SueloBajo(p + Vector3.up * 0.5f).y, 0.5f), p.z);
            foco = Vector3.Lerp(foco, soporte.position + Vector3.up * 1.2f, Time.unscaledDeltaTime * 4f);
            CamaraDeFrente(foco, orientacion, 50f, 4f);
            yield return null;
        }
        actor.Morir(TipoDano.Fuego, null);
        float dur = actor.DuracionMuerte(TipoDano.Fuego, null);
        Time.timeScale = 0.6f;
        float t = 0f, total = dur / 0.6f + 1.2f;
        while (t < total && !Saltar)
        {
            t += Time.unscaledDeltaTime;
            Transform cabeza = Hueso(actor.transform, "Head");
            Vector3 objetivo = t > total * 0.55f ? (cabeza != null ? cabeza.position + Vector3.up * 0.15f : soporte.position + Vector3.up * 0.35f) : soporte.position + Vector3.up * 1.2f;
            foco = Vector3.Lerp(foco, objetivo, Time.unscaledDeltaTime);
            CamaraDeFrente(foco, orientacion, Mathf.Lerp(50f, 20f, t / total), Mathf.Lerp(4f, 2.5f, t / total));
            yield return null;
        }
        yield return Hacia(v => negro = v, negro, 1f, Fundido);
    }

    // ── Lo mataste tú: se ve quién (tú) y cómo (el tubo, el chorro del extintor).
    IEnumerator RecrearAtaque(Baja b, PersonaAnimada actor, Transform soporte, float orientacion, List<GameObject> efectos)
    {
        bool extintor = b.Arma == "extintor";
        Vector3 adelante = Quaternion.Euler(0f, orientacion, 0f) * Vector3.forward;
        Vector3 lado = Vector3.Cross(Vector3.up, adelante);
        float separacion = extintor ? 2.2f : 1.05f;
        Transform soporteAtacante = new GameObject("Recreacion_Atacante").transform;
        soporteAtacante.SetPositionAndRotation(SueloBajo(soporte.position + adelante * separacion + Vector3.up * 0.5f),
                                               Quaternion.Euler(0f, orientacion + 180f, 0f));
        efectos.Add(soporteAtacante.gameObject);
        PersonaAnimada atacante = PersonaAnimada.Construir(soporteAtacante, b.Asesino);
        if (atacante != null) foreach (Collider c in atacante.GetComponentsInChildren<Collider>()) c.enabled = false;
        Transform mano = atacante != null ? Buscar(atacante.transform, "Wrist.R") : null;
        ParticleSystem chorro = null;
        if (mano != null) chorro = extintor ? ExtintorEnMano(mano, soporte) : TuboEnMano(mano);

        // De costado, para ver a los dos
        Vector3 medio = (soporte.position + soporteAtacante.position) * 0.5f + Vector3.up * 1.3f;
        float yawCostado = Quaternion.LookRotation(-lado).eulerAngles.y + 20f;
        ColocarCamara(medio, yawCostado, 3.4f);
        yield return Hacia(v => negro = v, 1f, 0f, Fundido * 0.6f);

        float t = 0f;
        bool golpe = false, murio = false;
        float durAnim = actor.DuracionMuerte(b.TipoCausa, b.Arma);
        float total = extintor ? 1.0f + durAnim / 0.6f + 1f : 1.2f + durAnim / 0.45f + 1f;
        total = Mathf.Clamp(total, 4.5f, 12f);
        while (t < total && !Saltar)
        {
            float dt = Time.unscaledDeltaTime;
            t += dt;
            if (extintor)
            {
                if (chorro != null && t > 0.4f && !chorro.isPlaying) chorro.Play();
                if (chorro != null && t > 4.2f && chorro.isPlaying) chorro.Stop();
                if (!murio && t > 0.8f) { murio = true; Time.timeScale = 0.6f; actor.Morir(b.TipoCausa, b.Arma); }
            }
            else
            {
                if (!golpe && t > 0.5f) { golpe = true; if (atacante != null) atacante.Gesto("Punch_Right", 0.8f, true); }
                if (!murio && t > 0.85f)
                {
                    murio = true;
                    Time.timeScale = 0.45f;
                    EfectosEstructura.SonidoGolpe(soporte.position + Vector3.up * 1.6f, 1f);
                    actor.Morir(b.TipoCausa, b.Arma);
                }
            }
            medio = Vector3.Lerp(medio, (soporte.position + soporteAtacante.position) * 0.5f + Vector3.up * (t > total * 0.6f ? 0.8f : 1.3f), dt);
            ColocarCamara(medio, yawCostado + t * 4f, Mathf.Lerp(3.4f, 2.8f, t / total));
            yield return null;
        }
        yield return Hacia(v => negro = v, negro, 1f, Fundido);
    }

    static Transform Buscar(Transform raiz, string sufijo)
    {
        if (raiz.name.EndsWith(sufijo)) return raiz;
        foreach (Transform h in raiz)
        {
            Transform r = Buscar(h, sufijo);
            if (r != null) return r;
        }
        return null;
    }

    static Material Lit(Color c)
    {
        Material m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Metallic", 0.7f);
        m.SetFloat("_Smoothness", 0.5f);
        return m;
    }

    /// <summary>Un tubo de acero en la mano del atacante.</summary>
    static ParticleSystem TuboEnMano(Transform mano)
    {
        GameObject tubo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(tubo.GetComponent<Collider>());
        tubo.name = "Recreacion_Tubo";
        tubo.transform.SetPositionAndRotation(mano.position, mano.rotation);
        tubo.transform.localScale = new Vector3(0.045f, 0.5f, 0.045f);
        tubo.transform.position += mano.up * 0.3f;
        tubo.GetComponent<Renderer>().sharedMaterial = Lit(new Color(0.55f, 0.56f, 0.58f));
        tubo.transform.SetParent(mano, true);
        return null;
    }

    /// <summary>El extintor en la mano y su chorro blanco apuntando a la cara de la víctima.</summary>
    static ParticleSystem ExtintorEnMano(Transform mano, Transform victima)
    {
        GameObject tanque = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(tanque.GetComponent<Collider>());
        tanque.name = "Recreacion_Extintor";
        tanque.transform.SetPositionAndRotation(mano.position + Vector3.down * 0.22f, Quaternion.identity);
        tanque.transform.localScale = new Vector3(0.16f, 0.25f, 0.16f);
        tanque.GetComponent<Renderer>().sharedMaterial = Lit(new Color(0.8f, 0.08f, 0.07f));
        tanque.transform.SetParent(mano, true);

        ParticleSystem ps = Particulas("Recreacion_Chorro", mano, FuegoVisual.MaterialHumo);
        ps.transform.position = mano.position;
        ps.transform.rotation = Quaternion.LookRotation(victima.position + Vector3.up * 1.6f - mano.position);
        ParticleSystem.MainModule m = ps.main;
        m.loop = true;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(4f, 6f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
        m.startColor = new Color(0.97f, 0.97f, 1f, 0.75f);
        m.maxParticles = 500;
        ParticleSystem.EmissionModule e = ps.emission;
        e.rateOverTime = 120f;
        ParticleSystem.ShapeModule sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Cone;
        sh.angle = 9f;
        sh.radius = 0.03f;
        ParticleSystem.SizeOverLifetimeModule sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(1f, 3.5f)));
        ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
        Material blanco = new Material(FuegoVisual.MaterialHumo);
        if (blanco.HasProperty("_BaseColor")) blanco.SetColor("_BaseColor", Color.white);
        pr.sharedMaterial = blanco;
        return ps;
    }

    /// <summary>Chispas de un cable pelado y su destello azul.</summary>
    static GameObject EfectoChispas(Transform actor)
    {
        ParticleSystem ps = Particulas("Recreacion_Chispas", actor, FuegoVisual.MaterialLlama);
        ps.transform.localPosition = new Vector3(0.35f, 1.1f, 0.25f);
        ParticleSystem.MainModule m = ps.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4.5f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.7f, 0.85f, 1f), new Color(1f, 1f, 0.8f));
        m.gravityModifier = 1.2f;
        ParticleSystem.EmissionModule e = ps.emission;
        e.rateOverTime = 70f;
        ParticleSystem.ShapeModule sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = 0.08f;
        Light l = new GameObject("Luz_Chispa").AddComponent<Light>();
        l.transform.SetParent(ps.transform, false);
        l.type = LightType.Point;
        l.color = new Color(0.6f, 0.75f, 1f);
        l.range = 5f;
        ps.Play();
        return ps.gameObject;
    }

    /// <summary>La multitud que pasa corriendo por encima (pisoteo).</summary>
    static List<(Transform t, Vector3 v)> Estampida(Transform victima, Vector3 adelante, List<GameObject> efectos)
    {
        List<(Transform, Vector3)> lista = new List<(Transform, Vector3)>();
        List<IdentidadPersona> ids = new List<IdentidadPersona>(FindObjectsByType<IdentidadPersona>());
        ids.RemoveAll(i => i == null || i.GetComponent<SaludJugador>() != null);
        Vector3 lado = Vector3.Cross(Vector3.up, adelante);
        for (int k = 0; k < 5 && ids.Count > 0; k++)
        {
            IdentidadPersona id = ids[Random.Range(0, ids.Count)];
            ids.Remove(id);
            Transform s = new GameObject("Recreacion_Multitud").transform;
            Vector3 dir = (lado + adelante * Random.Range(-0.2f, 0.2f)).normalized;
            s.SetPositionAndRotation(victima.position - dir * Random.Range(5f, 9f) + adelante * Random.Range(-0.6f, 0.6f), Quaternion.LookRotation(dir));
            efectos.Add(s.gameObject);
            PersonaAnimada p = PersonaAnimada.Construir(s, id);
            if (p == null) continue;
            foreach (Collider c in p.GetComponentsInChildren<Collider>()) c.enabled = false;
            p.Bucle("Run", 1f);
            lista.Add((s, dir * Random.Range(3.6f, 4.6f)));
        }
        return lista;
    }

    // ─────────────────────────────── Efectos de la recreación ───────────────────────────────

    static ParticleSystem Particulas(string nombre, Transform padre, Material mat)
    {
        GameObject go = new GameObject(nombre);
        go.transform.SetParent(padre, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = mat;
        pr.shadowCastingMode = ShadowCastingMode.Off;
        ParticleSystem.MainModule m = ps.main;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.useUnscaledTime = false;
        return ps;
    }

    /// <summary>Humo: una capa bajo el techo y jirones a los lados (la cara se sigue viendo).</summary>
    static GameObject EfectoHumo(Transform actor)
    {
        ParticleSystem ps = Particulas("Recreacion_Humo", actor, FuegoVisual.MaterialHumo);
        ps.transform.localPosition = Vector3.up * 2.55f;
        ParticleSystem.MainModule m = ps.main;
        m.startLifetime = new ParticleSystem.MinMaxCurve(4f, 6f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.15f);
        m.startSize = new ParticleSystem.MinMaxCurve(1.4f, 2.2f);
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.14f, 0.13f, 0.12f, 0.32f), new Color(0.25f, 0.24f, 0.22f, 0.22f));
        m.maxParticles = 90;
        ParticleSystem.ShapeModule sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(5f, 0.35f, 5f);
        ParticleSystem.EmissionModule e = ps.emission;
        e.rateOverTime = 14f;
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        ps.Simulate(3f, true, true);
        ps.Play();
        return ps.gameObject;
    }

    /// <summary>Llamas sobre el cuerpo.</summary>
    static GameObject EfectoLlamas(Transform actor)
    {
        ParticleSystem ps = Particulas("Recreacion_Llamas", actor, FuegoVisual.MaterialLlama);
        ps.transform.localPosition = Vector3.up * 0.9f;
        ParticleSystem.MainModule m = ps.main;
        m.simulationSpace = ParticleSystemSimulationSpace.Local;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.75f, 0.3f), new Color(1f, 0.4f, 0.1f));
        m.maxParticles = 300;
        ParticleSystem.ShapeModule sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(0.5f, 1.5f, 0.35f);
        ParticleSystem.VelocityOverLifetimeModule v = ps.velocityOverLifetime;
        v.enabled = true;
        v.space = ParticleSystemSimulationSpace.World;
        v.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        v.y = new ParticleSystem.MinMaxCurve(1f, 1.6f);
        v.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        ParticleSystem.EmissionModule e = ps.emission;
        e.rateOverTime = 110f;
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.9f, 0.6f), 0f), new GradientColorKey(new Color(0.9f, 0.25f, 0.05f), 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        Light l = new GameObject("Luz_Llamas").AddComponent<Light>();
        l.transform.SetParent(ps.transform, false);
        l.type = LightType.Point;
        l.color = new Color(1f, 0.55f, 0.2f);
        l.range = 6f;
        l.intensity = 3f;
        ps.Play();
        return ps.gameObject;
    }

    /// <summary>Pedazos de cielo raso y concreto que le caen encima (traumatismo / aplastamiento).</summary>
    static List<GameObject> EscombrosQueCaen(Transform actor)
    {
        List<GameObject> lista = new List<GameObject>();
        Vector3 cabeza = actor.position + Vector3.up * 1.6f;
        for (int i = 0; i < 4; i++)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = "Recreacion_Escombro";
            bool grande = i == 0;
            g.transform.localScale = grande ? new Vector3(0.9f, 0.25f, 0.7f) : new Vector3(Random.Range(0.2f, 0.5f), 0.08f, Random.Range(0.2f, 0.5f));
            g.transform.position = cabeza + Vector3.up * (grande ? 1.3f : Random.Range(1.4f, 2.2f)) + new Vector3(Random.Range(-0.4f, 0.4f), 0f, Random.Range(-0.4f, 0.4f));
            g.transform.rotation = Quaternion.Euler(Random.Range(-20f, 20f), Random.Range(0f, 360f), Random.Range(-20f, 20f));
            Renderer r = g.GetComponent<Renderer>();
            Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetColor("_BaseColor", grande ? new Color(0.55f, 0.54f, 0.5f) : new Color(0.85f, 0.85f, 0.82f));
            r.sharedMaterial = mat;
            Rigidbody rb = g.AddComponent<Rigidbody>();
            rb.mass = grande ? 60f : 4f;
            rb.linearVelocity = Vector3.down * 2.5f;
            rb.AddTorque(Random.insideUnitSphere * 4f, ForceMode.VelocityChange);
            lista.Add(g);
        }
        return lista;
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
        color.saturation.Override(-60f);
        color.contrast.Override(24f);
        color.postExposure.Override(0.45f);
        Vignette vineta = perfil.Add<Vignette>(true);
        vineta.color.Override(Color.black);
        vineta.intensity.Override(0.28f);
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
        int huerfanos = 0;
        foreach (Baja b in bajas) huerfanos += b.Huerfanos;
        if (huerfanos > 0) l.Add(huerfanos == 1 ? "Un niño se quedó sin su padre o su madre." : $"{huerfanos} niños se quedaron sin su padre o su madre.");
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
        if (alphaReinicio > 0.001f) { DibujarResultados(W, H, alphaReinicio); DibujarReinicio(W, H, alphaReinicio); }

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
        bool historia = !string.IsNullOrEmpty(b.Vida) || !string.IsNullOrEmpty(b.Deja);
        float ancho = historia ? 940f : 820f, alto = historia ? 560f : 400f;
        Rect r = new Rect(W * 0.5f - ancho * 0.5f, H * 0.5f - alto * 0.5f + (1f - a) * 14f, ancho, alto);
        GUI.color = new Color(1, 1, 1, a);

        Rect foto = new Rect(r.x + 20f, r.y + 20f, 288f, 360f);
        EstiloHUD.Panel(new Rect(foto.x - 6f, foto.y - 6f, foto.width + 12f, foto.height + 12f), new Color(0.85f, 0.83f, 0.78f, a));
        if (retratoActual != null) GUI.DrawTexture(foto, retratoActual, ScaleMode.ScaleAndCrop);

        float x = foto.xMax + 40f;
        float w = r.xMax - x;
        string rotulo = b.ControladaPorJugador ? "LA CONTROLABAS TÚ" : (b.Rol ?? "").ToUpper();
        if (!string.IsNullOrEmpty(b.Situacion)) rotulo += "  ·  " + b.Situacion.ToUpper();
        EstiloHUD.Etiqueta(new Rect(x, r.y + 40f, w, 22f), rotulo,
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
        EstiloHUD.Etiqueta(new Rect(x, r.y + 252f, w - 20f, 60f), Mayus(b.Causa) + ".", causa, new Color(0.95f, 0.85f, 0.75f, a));
        causa.wordWrap = false;

        if (historia)
        {
            // Quién era…
            GUIStyle vida = EstiloHUD.Estilo(15);
            vida.wordWrap = true;
            vida.alignment = TextAnchor.UpperLeft;
            EstiloHUD.Etiqueta(new Rect(x, r.y + 318f, w - 20f, 110f), b.Vida ?? "", vida, new Color(0.82f, 0.82f, 0.8f, a));
            vida.wordWrap = false;
            // …y a quién deja atrás.
            GUIStyle deja = EstiloHUD.Estilo(18, FontStyle.BoldAndItalic);
            deja.wordWrap = true;
            deja.alignment = TextAnchor.UpperLeft;
            EstiloHUD.Etiqueta(new Rect(x, r.y + 436f, w - 20f, 100f), b.Deja ?? "", deja, new Color(1f, 0.93f, 0.82f, a));
            deja.wordWrap = false;
        }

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
    /// <summary>Resultados del simulacro: éxito/fracaso, tiempo, personas salvadas y misiones.</summary>
    void DibujarResultados(float W, float H, float a)
    {
        Color antes = GUI.color;
        float ancho = 820f;
        float x = W * 0.5f - ancho * 0.5f, y = H * 0.08f;
        bool exito = datos.FueExitoso;
        EstiloHUD.Etiqueta(new Rect(x, y, ancho, 50f), exito ? "SIMULACRO EXITOSO" : "SIMULACRO FALLIDO",
            EstiloHUD.Estilo(40, FontStyle.Bold, TextAnchor.MiddleCenter), exito ? new Color(0.45f, 1f, 0.55f, a) : new Color(1f, 0.4f, 0.35f, a));
        y += 50f;
        if (!string.IsNullOrEmpty(datos.MotivoResultado))
        {
            GUIStyle m = EstiloHUD.Estilo(16, FontStyle.Italic, TextAnchor.MiddleCenter);
            m.wordWrap = true;
            EstiloHUD.Etiqueta(new Rect(x, y, ancho, 38f), datos.MotivoResultado, m, new Color(0.8f, 0.8f, 0.78f, a));
            m.wordWrap = false;
            y += 40f;
        }
        GUI.color = new Color(1, 1, 1, 0.3f * a);
        GUI.DrawTexture(new Rect(x + 60f, y, ancho - 120f, 1f), Texture2D.whiteTexture);
        GUI.color = antes;
        y += 10f;

        int min = Mathf.FloorToInt(datos.TiempoEvacuacionSegundos / 60f), seg = Mathf.FloorToInt(datos.TiempoEvacuacionSegundos % 60f);
        (string, string, Color)[] filas =
        {
            ("Puntuación total", $"{datos.PuntuacionTotal} pts", new Color(1f, 0.84f, 0.36f, a)),
            ("Tiempo de evacuación", $"{min:00}:{seg:00}", new Color(1f, 1f, 1f, a)),
            ("Personas salvadas (heridas, atrapadas, desorientadas)", $"{datos.PersonasEspecialesSalvadas} / {datos.MetaPersonasEspeciales}", new Color(1f, 1f, 1f, a)),
            ("Personas evacuadas", $"{datos.TotalPersonasEvacuadas} / {datos.TotalPersonasEdificio}", new Color(1f, 1f, 1f, a)),
            ("Víctimas", datos.BajasTotales.ToString(), new Color(1f, 1f, 1f, a)),
            ("Misiones cumplidas", $"{datos.MisionesCumplidas} / {datos.TotalMisiones}", new Color(1f, 1f, 1f, a)),
        };
        GUIStyle izq = EstiloHUD.Estilo(19, FontStyle.Normal, TextAnchor.MiddleLeft);
        GUIStyle der = EstiloHUD.Estilo(21, FontStyle.Bold, TextAnchor.MiddleRight);
        for (int i = 0; i < filas.Length; i++)
        {
            var (k, v, colVal) = filas[i];
            EstiloHUD.Etiqueta(new Rect(x + 60f, y, ancho - 240f, 28f), k, izq, i == 0 ? new Color(1f, 0.92f, 0.65f, a) : new Color(0.85f, 0.85f, 0.85f, a));
            EstiloHUD.Etiqueta(new Rect(x + ancho - 240f, y, 180f, 28f), v, der, colVal);
            y += 30f;
            if (i == 0)
            {
                string desglose = $"Decano: {datos.DecanosSalvados}×100 · Seg: {datos.SeguridadSalvados}×60 · Doc: {datos.DocentesSalvados}×50 · " +
                                  $"Adm: {datos.AdministrativosSalvados}×50 · Téc: {datos.TecnicosSalvados}×45 · Limp: {datos.LimpiezaSalvados}×40 · Alum: {datos.AlumnosSalvados}×30";
                EstiloHUD.Etiqueta(new Rect(x + 60f, y, ancho - 120f, 22f), desglose,
                    EstiloHUD.Estilo(13, FontStyle.Normal, TextAnchor.MiddleLeft), new Color(0.75f, 0.78f, 0.84f, a));
                y += 24f;
            }
        }
        if (datos.DetalleMisiones != null)
        {
            GUIStyle mis = EstiloHUD.Estilo(15, FontStyle.Normal, TextAnchor.MiddleLeft);
            foreach (string d in datos.DetalleMisiones)
            {
                EstiloHUD.Etiqueta(new Rect(x + 80f, y, ancho - 120f, 24f), d, mis, new Color(0.75f, 0.75f, 0.72f, a));
                y += 24f;
            }
        }
        GUI.color = antes;
    }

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
        float yBase = H * 0.8f - 35f;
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

/// <summary>Luz que tiembla como fuego, chispas o polvo (para las recreaciones).</summary>
public class LuzTemblorosa : MonoBehaviour
{
    Light luz;
    float baseInt, amplitud, velocidad, semilla;

    public void Configurar(float intensidad, float amp, float vel)
    {
        luz = GetComponent<Light>();
        baseInt = intensidad; amplitud = amp; velocidad = vel;
        semilla = Random.value * 100f;
    }

    void Update()
    {
        if (luz == null) return;
        float t = Time.unscaledTime * velocidad + semilla;
        float n = Mathf.PerlinNoise(t, semilla) * 2f - 1f;
        float chispa = velocidad > 15f && Random.value < 0.08f ? 0f : 1f;   // eléctrico: cortes bruscos
        luz.intensity = Mathf.Max(0f, baseInt * (1f + n * amplitud)) * chispa;
    }
}
