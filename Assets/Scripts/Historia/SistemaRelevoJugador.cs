using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Al morir el personaje del jugador:
/// 1) Cámara lenta en blanco y negro mostrando cómo cae su cuerpo, con nombre y fechas de nacimiento/fallecimiento.
/// 2) La cámara sale del cuerpo y VUELA por los pasillos hasta la persona viva más cercana y entra en su cabeza.
/// 3) Controlas a esa persona con lo que ella llevaba (extintor, barra, botiquines).
///    Tu cuerpo anterior queda en el piso con tus cosas: puedes volver a recogerlas con [E].
/// 4) A la derecha aparece su nombre sobre un degradado negro durante ~10 s.
/// Si no queda nadie con vida dentro del edificio, termina el simulacro.
/// </summary>
public class SistemaRelevoJugador : MonoBehaviour
{
    [SerializeField] float escalaTiempoLenta = 0.2f;
    [SerializeField] float segundosTarjetaMuerte = 4.5f;
    [SerializeField] float segundosNombreVisible = 10f;

    ControladorPrimeraPersona controlador;
    SaludJugador salud;
    IdentidadPersona identidad;
    InventarioPersona inventario;
    Camera camara;

    bool enSecuencia;
    static SistemaRelevoJugador instancia;

    /// <summary>True durante la muerte en cámara lenta y el vuelo hacia otra persona.</summary>
    public static bool SecuenciaActiva => instancia != null && instancia.enSecuencia;
    bool nombreInicialMostrado;
    float alphaTarjeta;
    string lineaNombre, lineaFechas, lineaCausa;

    float horaNombre = -100f;
    string nombreHUD, detalleHUD, vidaHUD, lineaDeja;
    GUIStyle estVidaDer;

    Volume volumen;
    GUIStyle estNombre, estFechas, estCausa, estNombreDer, estDetalleDer;
    Texture2D texIzq, texDer;

    public bool EnSecuencia => enSecuencia;
    public IdentidadPersona Identidad => identidad;

    void Awake()
    {
        instancia = this;
        controlador = GetComponent<ControladorPrimeraPersona>();
        salud = GetComponent<SaludJugador>();
        identidad = GetComponent<IdentidadPersona>();
        if (identidad == null)
        {
            identidad = IdentidadPersona.Asignar(gameObject, "Estudiante de la FICCT", new Color(0.25f, 0.4f, 0.7f));
        }
        inventario = GetComponent<InventarioPersona>();
        if (inventario == null) inventario = gameObject.AddComponent<InventarioPersona>();
    }

    void Start()
    {
        // Los ojos del jugador a la altura de su personaje.
        if (controlador != null && identidad != null) controlador.AjustarEstatura(identidad.Estatura);
        AplicarResistencia();
    }

    /// <summary>Cada persona aguanta distinto corriendo: el jugador hereda la resistencia de quien controla.</summary>
    void AplicarResistencia()
    {
        SistemaEstamina e = GetComponent<SistemaEstamina>();
        if (e != null && identidad != null) e.AplicarResistencia(identidad.Resistencia);
    }

    void Update()
    {
        // La primera vez que tomas el control (al llegar a la facultad) también se muestra tu nombre.
        if (!nombreInicialMostrado && controlador != null && controlador.enabled && !enSecuencia)
        {
            nombreInicialMostrado = true;
            MostrarNombre();
        }
    }

    public void MostrarNombre()
    {
        nombreHUD = identidad.Nombre.ToUpperInvariant();
        detalleHUD = $"{identidad.Rol}  ·  {identidad.Edad} años  ·  {identidad.Estatura:0.00} m" + System.Environment.NewLine + identidad.TextoHabilidades() + "  ·  " + identidad.TextoResistencia;
        vidaHUD = string.IsNullOrEmpty(identidad.Vida) ? null : identidad.Vida;
        horaNombre = Time.unscaledTime;
    }

    /// <summary>Llamado por <see cref="SaludJugador"/> en lugar de terminar el simulacro.</summary>
    TipoDano causaMuerte = TipoDano.Generico;

    public void AlMorirJugador(TipoDano causa)
    {
        if (enSecuencia) return;
        StartCoroutine(Secuencia(causa));
    }

    // ─────────────────────────────── Secuencia ───────────────────────────────

    IEnumerator Secuencia(TipoDano causa)
    {
        enSecuencia = true;
        horaNombre = -100f;
        Baja baja = RegistroBajas.Registrar(identidad, causa, true);
        if (salud != null) RegistroBajas.Completar(baja, salud.UltimoDano);
        causaMuerte = causa;

        lineaNombre = identidad.Nombre.ToUpperInvariant();
        lineaFechas = $"{IdentidadPersona.Fecha(baja.Nacimiento)}   —   {IdentidadPersona.Fecha(baja.Fallecimiento)}";
        lineaCausa = $"{identidad.Rol}  ·  {baja.Causa}";
        lineaDeja = identidad.Deja;

        // Tu cuerpo queda en el piso con todo lo que llevabas.
        Vector3 posMuerte = transform.position;
        float yaw = transform.eulerAngles.y;
        GameObject cadaver = CrearCadaver(posMuerte, yaw);
        if (baja != null) { baja.Cuerpo = cadaver; baja.Posicion = cadaver.transform.position; }
        inventario.SincronizarDesdeHerramientas();
        CuerpoSaqueable.Crear(cadaver, identidad.Nombre, inventario);
        inventario.VaciarJugador();

        camara = Camera.main;
        Transform padreCam = camara != null ? camara.transform.parent : null;
        Vector3 posLocalCam = camara != null ? camara.transform.localPosition : new Vector3(0f, 1.6f, 0f);
        Quaternion rotLocalCam = camara != null ? camara.transform.localRotation : Quaternion.identity;
        if (camara != null) camara.transform.SetParent(null, true);

        // 0) Como muere una persona de verdad: negro de golpe y silencio.
        negroMuerte = 1f;
        float volumenAntes = AudioListener.volume;
        AudioListener.volume = 0f;
        float espera = 0f;
        while (espera < 2.2f && !SimulacroTerminado()) { espera += Time.unscaledDeltaTime; yield return null; }

        // 1) Cámara lenta orbitando el cuerpo (vuelve la imagen, en blanco y negro)
        ActivarBlancoYNegro();
        StartCoroutine(SalirDelNegro(volumenAntes));
        yield return OrbitarCadaver(cadaver, yaw);

        // 2) Busca a quién controlar y vuela hasta esa persona
        NPCBase siguiente = null;
        for (int intento = 0; intento < 4 && !SimulacroTerminado(); intento++)
        {
            siguiente = BuscarRelevo(camara != null ? camara.transform.position : posMuerte);
            if (siguiente == null) break;
            yield return VolarHacia(siguiente, posLocalCam);
            if (siguiente != null && siguiente.EstaVivo) break;
            siguiente = null; // murió mientras volábamos: buscar otra
        }

        RestaurarTiempo();
        alphaTarjeta = 0f;
        if (volumen != null) volumen.weight = 0f;
        if (camara != null)
        {
            camara.transform.SetParent(padreCam, false);
            camara.transform.localPosition = posLocalCam;
            camara.transform.localRotation = rotLocalCam;
        }

        if (siguiente == null)
        {
            enSecuencia = false;
            if (GestorSimulacro.Instancia != null && !GestorSimulacro.Instancia.SimulacroFinalizado)
            {
                GestorSimulacro.Instancia.FinalizarPorMuerteJugador(
                    "murió " + identidad.Nombre + " y ya no queda nadie más con vida dentro del edificio");
            }
            yield break;
        }

        // 3) Tomas el control (con su identidad y sus cosas)
        IdentidadPersona idNueva = siguiente.GetComponent<IdentidadPersona>();
        if (idNueva != null) identidad.CopiarDe(idNueva);
        if (controlador != null) controlador.AjustarEstatura(identidad.Estatura);
        InventarioPersona invNuevo = siguiente.GetComponent<InventarioPersona>();
        if (invNuevo != null) inventario.CopiarDe(invNuevo);
        Poseer(siguiente);
        AplicarResistencia();
        inventario.AplicarAHerramientas();

        enSecuencia = false;
        MostrarNombre();
    }

    float negroMuerte;

    IEnumerator SalirDelNegro(float volumenAntes)
    {
        float t = 0f;
        while (t < 1.6f)
        {
            t += Time.unscaledDeltaTime;
            negroMuerte = 1f - Mathf.Clamp01(t / 1.6f);
            AudioListener.volume = Mathf.Lerp(0f, volumenAntes, Mathf.Clamp01(t / 1.6f));
            yield return null;
        }
        negroMuerte = 0f;
        AudioListener.volume = volumenAntes;
    }

    IEnumerator OrbitarCadaver(GameObject cadaver, float yaw)
    {
        Vector3 inicioCam = camara != null ? camara.transform.position : cadaver.transform.position + Vector3.up * 1.6f;
        Quaternion inicioRot = camara != null ? camara.transform.rotation : Quaternion.identity;
        Vector3 lado = Quaternion.Euler(0f, yaw + 140f, 0f) * Vector3.forward;
        float t = 0f;
        while (t < segundosTarjetaMuerte)
        {
            if (SimulacroTerminado()) yield break;
            t += Time.unscaledDeltaTime;

            float escala = Mathf.Lerp(1f, escalaTiempoLenta, Mathf.Clamp01(t / 0.5f));
            Time.timeScale = escala;
            Time.fixedDeltaTime = 0.02f * escala;
            if (volumen != null) volumen.weight = Mathf.Clamp01(t / 0.8f);

            if (camara != null && cadaver != null)
            {
                Vector3 foco = cadaver.transform.position + Vector3.up * 0.5f;
                Vector3 orbita = Quaternion.Euler(0f, t * 9f, 0f) * lado * 3.2f + Vector3.up * 2.1f;
                Vector3 destino = ProtegerDeParedes(foco, foco + orbita);
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 1.4f));
                camara.transform.position = Vector3.Lerp(inicioCam, destino, k);
                camara.transform.rotation = Quaternion.Slerp(inicioRot, Quaternion.LookRotation(foco - camara.transform.position), k);
            }
            alphaTarjeta = Mathf.Clamp01((t - 0.9f) / 0.8f);
            yield return null;
        }
    }

    /// <summary>La cámara recorre el camino (NavMesh) hasta la cabeza de la persona y se mete en ella.</summary>
    IEnumerator VolarHacia(NPCBase npc, Vector3 offsetOjos)
    {
        if (camara == null) yield break;

        // La persona se queda quieta mientras llegamos.
        npc.BajoOrdenes = true;
        npc.Motor.Detener();
        AyudanteNPC ayudante = npc.GetComponent<AyudanteNPC>();
        if (ayudante != null) Destroy(ayudante);

        Vector3 inicio = camara.transform.position;
        Quaternion rotInicio = camara.transform.rotation;

        List<Vector3> puntos = new List<Vector3> { inicio };
        NavMeshPath camino = new NavMeshPath();
        Vector3 desdeSuelo = inicio;
        if (NavMesh.SamplePosition(inicio, out NavMeshHit hs, 6f, NavMesh.AllAreas)) desdeSuelo = hs.position;
        if (NavMesh.CalculatePath(desdeSuelo, npc.transform.position, NavMesh.AllAreas, camino) && camino.corners.Length > 1)
        {
            for (int i = 1; i < camino.corners.Length - 1; i++)
            {
                puntos.Add(camino.corners[i] + Vector3.up * 2.1f);
            }
        }
        Vector3 ojos = npc.transform.position + npc.transform.rotation * offsetOjos;
        puntos.Add(ojos - npc.transform.forward * 1.6f + Vector3.up * 0.35f);
        puntos.Add(ojos);

        float largo = 0f;
        for (int i = 1; i < puntos.Count; i++) largo += Vector3.Distance(puntos[i - 1], puntos[i]);
        float duracion = Mathf.Clamp(largo / 11f, 1.6f, 4.5f);

        Renderer[] cuerpoNpc = npc.GetComponentsInChildren<Renderer>();
        Quaternion rotFinal = Quaternion.Euler(0f, npc.transform.eulerAngles.y, 0f);
        float escalaInicial = Time.timeScale;
        float pesoInicial = volumen != null ? volumen.weight : 0f;
        float alphaInicial = alphaTarjeta;
        float t = 0f;

        while (t < duracion)
        {
            if (SimulacroTerminado() || npc == null || !npc.EstaVivo) yield break;
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / duracion);

            // El tiempo vuelve a la normalidad y el color regresa durante el vuelo.
            float escala = Mathf.Lerp(escalaInicial, 1f, Mathf.Clamp01(u * 2.5f));
            Time.timeScale = escala;
            Time.fixedDeltaTime = 0.02f * escala;
            if (volumen != null) volumen.weight = Mathf.Lerp(pesoInicial, 0f, Mathf.Clamp01(u * 1.6f));
            alphaTarjeta = Mathf.Lerp(alphaInicial, 0f, Mathf.Clamp01(u * 4f));

            float s = Mathf.SmoothStep(0f, 1f, u) * largo;
            Vector3 pos = PuntoEnCamino(puntos, s);
            Vector3 adelante = PuntoEnCamino(puntos, Mathf.Min(largo, s + 3f));
            camara.transform.position = pos;

            Quaternion mirar = (adelante - pos).sqrMagnitude > 0.01f ? Quaternion.LookRotation(adelante - pos) : camara.transform.rotation;
            float finalMezcla = Mathf.Clamp01((u - 0.8f) / 0.2f);
            Quaternion objetivo = Quaternion.Slerp(mirar, rotFinal, finalMezcla);
            camara.transform.rotation = Quaternion.Slerp(camara.transform.rotation, objetivo, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 8f));
            if (u < 0.08f) camara.transform.rotation = Quaternion.Slerp(rotInicio, objetivo, u / 0.08f);

            // Al entrar en la cabeza se oculta su cuerpo (no tapa la vista).
            if (Vector3.Distance(pos, ojos) < 1.3f)
            {
                foreach (Renderer r in cuerpoNpc) if (r != null) r.enabled = false;
            }
            yield return null;
        }
    }

    static Vector3 PuntoEnCamino(List<Vector3> p, float distancia)
    {
        for (int i = 1; i < p.Count; i++)
        {
            float tramo = Vector3.Distance(p[i - 1], p[i]);
            if (distancia <= tramo || i == p.Count - 1)
            {
                return Vector3.Lerp(p[i - 1], p[i], tramo > 0.001f ? Mathf.Clamp01(distancia / tramo) : 1f);
            }
            distancia -= tramo;
        }
        return p[p.Count - 1];
    }

    static Vector3 ProtegerDeParedes(Vector3 foco, Vector3 destino)
    {
        if (Physics.Linecast(foco, destino, out RaycastHit h, ~0, QueryTriggerInteraction.Ignore) &&
            h.collider.GetComponentInParent<CharacterController>() == null)
        {
            return h.point + (foco - destino).normalized * 0.3f;
        }
        return destino;
    }

    bool SimulacroTerminado()
    {
        return GestorSimulacro.Instancia != null && GestorSimulacro.Instancia.SimulacroFinalizado;
    }

    void RestaurarTiempo()
    {
        Time.timeScale = 1f;
        Time.fixedDeltaTime = 0.02f;
    }

    GameObject CrearCadaver(Vector3 pos, float yaw)
    {
        CharacterController cc = GetComponent<CharacterController>();
        float pies = cc != null ? pos.y + cc.center.y - cc.height * 0.5f : pos.y - 0.9f;

        GameObject go = new GameObject($"Cuerpo_{identidad.Nombre}");
        go.transform.SetPositionAndRotation(new Vector3(pos.x, pies + 0.02f, pos.z), Quaternion.Euler(0f, yaw, 0f));
        Transform figura = FiguraPersona.Construir(go.transform, identidad);
        PersonaAnimada persona = figura != null ? figura.GetComponent<PersonaAnimada>() : null;

        CapsuleCollider col = go.AddComponent<CapsuleCollider>();
        Rigidbody rb = go.AddComponent<Rigidbody>();
        rb.mass = 70f;
        rb.angularDamping = 0.8f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        if (persona != null)
        {
            // Se desploma con la animación de muerte (en cámara lenta durante la secuencia).
            persona.Morir(causaMuerte);
            col.height = 0.6f;
            col.radius = 0.3f;
            col.center = new Vector3(0f, 0.3f, 0f);
            rb.constraints = RigidbodyConstraints.FreezeRotation;
        }
        else
        {
            col.height = 1.75f;
            col.radius = 0.22f;
            col.center = new Vector3(0f, 0.875f, 0f);
            Vector3 dir = Quaternion.Euler(0f, yaw + Random.Range(-70f, 70f), 0f) * Vector3.forward;
            rb.AddForceAtPosition(dir * 55f, go.transform.position + Vector3.up * 1.5f, ForceMode.Impulse);
        }

        if (cc != null) Physics.IgnoreCollision(cc, col, true);
        StartCoroutine(ReactivarColision(cc, col));
        return go;
    }

    IEnumerator ReactivarColision(CharacterController cc, Collider col)
    {
        // Una vez que el jugador está en otro cuerpo, el cadáver vuelve a ser sólido.
        while (enSecuencia) yield return null;
        yield return new WaitForSeconds(1f);
        if (cc != null && col != null) Physics.IgnoreCollision(cc, col, false);
    }

    NPCBase BuscarRelevo(Vector3 cerca)
    {
        NPCBase mejor = null;
        float mejorPuntaje = float.MaxValue;
        foreach (NPCBase n in FindObjectsByType<NPCBase>())
        {
            if (n == null || !n.EstaVivo || n.NecesitaAyuda) continue;
            if (n.EstadoActual == EstadoNPC.ASalvo || n.EstadoActual == EstadoNPC.Incapacitado) continue;
            if (n.Salud != null && n.Salud.PorcentajeVida < 0.15f) continue;
            Transform patio = n.PuntoEncuentro;
            if (patio != null && Vector3.Distance(n.transform.position, patio.position) < 12f) continue;

            float puntaje = Vector3.Distance(n.transform.position, cerca) - (n.Salud != null ? n.Salud.PorcentajeVida * 10f : 0f);
            if (puntaje < mejorPuntaje)
            {
                mejorPuntaje = puntaje;
                mejor = n;
            }
        }
        return mejor;
    }

    void Poseer(NPCBase npc)
    {
        Vector3 pies = npc.transform.position;
        float yaw = npc.transform.eulerAngles.y;

        foreach (NPCBase otro in FindObjectsByType<NPCBase>())
        {
            if (otro != null && otro != npc && otro.Guia == npc.transform) otro.CambiarGuia(transform);
        }
        AyudanteNPC ayudante = npc.GetComponent<AyudanteNPC>();
        if (ayudante != null) AyudanteNPC.Grupo.Remove(ayudante);

        if (GestorSimulacro.Instancia != null) GestorSimulacro.Instancia.QuitarNPC(npc);
        npc.gameObject.SetActive(false);
        Destroy(npc.gameObject);

        CharacterController cc = GetComponent<CharacterController>();
        float offset = cc != null ? cc.height * 0.5f - cc.center.y + cc.skinWidth + 0.02f : 1f;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        if (controlador != null) controlador.Teletransportar(pies + Vector3.up * offset);
        else transform.position = pies + Vector3.up * offset;

        if (salud != null) salud.Reencarnar();
        if (controlador != null) controlador.enabled = true;
    }

    void ActivarBlancoYNegro()
    {
        if (volumen == null)
        {
            GameObject go = new GameObject("Volumen_Muerte");
            volumen = go.AddComponent<Volume>();
            volumen.isGlobal = true;
            volumen.priority = 500f;
            VolumeProfile perfil = ScriptableObject.CreateInstance<VolumeProfile>();
            ColorAdjustments color = perfil.Add<ColorAdjustments>(true);
            color.saturation.Override(-92f);
            color.contrast.Override(22f);
            color.postExposure.Override(-0.3f);
            Vignette vineta = perfil.Add<Vignette>(true);
            vineta.intensity.Override(0.5f);
            vineta.smoothness.Override(0.6f);
            volumen.profile = perfil;
        }
        volumen.weight = 0f;

        if (Camera.main != null)
        {
            UniversalAdditionalCameraData datos = Camera.main.GetUniversalAdditionalCameraData();
            if (datos != null) datos.renderPostProcessing = true;
        }
    }

    // ─────────────────────────────── Interfaz ───────────────────────────────

    void PrepararEstilos()
    {
        if (estNombre != null) return;
        estNombre = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold };
        estFechas = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft };
        estCausa = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Italic };
        estNombreDer = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold };
        estDetalleDer = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleRight };

        texIzq = new Texture2D(256, 1) { wrapMode = TextureWrapMode.Clamp };
        texDer = new Texture2D(256, 1) { wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < 256; x++)
        {
            float a = x / 255f;
            texIzq.SetPixel(x, 0, new Color(0, 0, 0, Mathf.Clamp01(1.2f - a)));        // negro a la izquierda
            texDer.SetPixel(x, 0, new Color(0, 0, 0, Mathf.Clamp01(a * a * 1.1f)));     // negro a la derecha
        }
        texIzq.Apply();
        texDer.Apply();
    }

    void OnGUI()
    {
        EscalaUI.Restablecer();
        GUI.depth = -1000;
        float h = Screen.height, w = Screen.width;
        PrepararEstilos();

        // Negro de golpe al morir
        if (negroMuerte > 0.001f)
        {
            GUI.color = new Color(0f, 0f, 0f, negroMuerte);
            GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        // Tarjeta de muerte (cámara lenta)
        if (enSecuencia && alphaTarjeta > 0f)
        {
            estNombre.fontSize = Mathf.RoundToInt(h * 0.072f);
            estFechas.fontSize = Mathf.RoundToInt(h * 0.038f);
            estCausa.fontSize = Mathf.RoundToInt(h * 0.03f);

            float franja = h * 0.11f * alphaTarjeta;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, w, franja), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0, h - franja, w, franja), Texture2D.whiteTexture);

            GUI.color = new Color(1, 1, 1, alphaTarjeta * 0.85f);
            GUI.DrawTexture(new Rect(0, h * 0.58f, w * 0.7f, h * 0.3f), texIzq);

            float x = w * 0.07f, y = h * 0.62f;
            GUI.color = new Color(1, 1, 1, alphaTarjeta);
            GUI.DrawTexture(new Rect(x - w * 0.015f, y + h * 0.01f, 3f, h * 0.19f), Texture2D.whiteTexture);
            GUI.Label(new Rect(x, y - h * 0.01f, w * 0.9f, h * 0.09f), lineaNombre, estNombre);
            GUI.color = new Color(0.85f, 0.82f, 0.75f, alphaTarjeta);
            GUI.Label(new Rect(x, y + h * 0.08f, w * 0.9f, h * 0.05f), lineaFechas, estFechas);
            GUI.color = new Color(0.7f, 0.7f, 0.7f, alphaTarjeta);
            GUI.Label(new Rect(x, y + h * 0.13f, w * 0.9f, h * 0.05f), lineaCausa, estCausa);
            if (!string.IsNullOrEmpty(lineaDeja))
            {
                GUI.color = new Color(0.95f, 0.82f, 0.7f, alphaTarjeta);
                estCausa.fontSize = Mathf.RoundToInt(h * 0.026f);
                GUI.Label(new Rect(x, y + h * 0.18f, w * 0.85f, h * 0.06f), lineaDeja, estCausa);
            }
        }

        // Nombre de la persona que controlas (a la derecha, ~10 s)
        float edad = Time.unscaledTime - horaNombre;
        if (!enSecuencia && edad < segundosNombreVisible && nombreHUD != null)
        {
            float a = Mathf.Clamp01(edad / 0.6f) * Mathf.Clamp01((segundosNombreVisible - edad) / 1.2f);
            float desliz = (1f - Mathf.Clamp01(edad / 0.6f)) * w * 0.04f;
            estNombreDer.fontSize = Mathf.RoundToInt(h * 0.052f);
            estDetalleDer.fontSize = Mathf.RoundToInt(h * 0.028f);

            Rect zona = new Rect(w * 0.42f, h * 0.2f, w * 0.58f, h * 0.17f);
            GUI.color = new Color(1, 1, 1, a * 0.9f);
            GUI.DrawTexture(zona, texDer);

            float margen = w * 0.035f;
            GUI.color = new Color(1, 1, 1, a);
            GUI.Label(new Rect(zona.x - margen + desliz, zona.y + h * 0.008f, zona.width, h * 0.07f), nombreHUD, estNombreDer);
            GUI.color = new Color(0.82f, 0.8f, 0.74f, a);
            GUI.Label(new Rect(zona.x - margen + desliz, zona.y + h * 0.075f, zona.width, h * 0.085f), detalleHUD, estDetalleDer);
            GUI.color = new Color(0.85f, 0.15f, 0.12f, a);
            GUI.DrawTexture(new Rect(w - margen * 0.6f, zona.y + h * 0.015f, 4f, h * 0.13f), Texture2D.whiteTexture);
            if (vidaHUD != null)
            {
                // Quién es esta persona (su historia)
                if (estVidaDer == null) estVidaDer = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperRight, fontStyle = FontStyle.Italic, wordWrap = true };
                estVidaDer.fontSize = Mathf.RoundToInt(h * 0.022f);
                GUI.color = new Color(0.9f, 0.86f, 0.78f, a * 0.95f);
                GUI.Label(new Rect(w * 0.5f - margen + desliz, zona.yMax + h * 0.01f, w * 0.5f, h * 0.12f), vidaHUD, estVidaDer);
            }
        }
        GUI.color = Color.white;
    }

    void OnDestroy()
    {
        if (enSecuencia) RestaurarTiempo();
        if (volumen != null) Destroy(volumen.gameObject);
    }
}
