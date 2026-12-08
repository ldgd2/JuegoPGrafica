using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// La gente durante la emergencia:
/// · Los que están cerca y no saben qué hacer se te pegan y te siguen ("¡Te sigo!").
/// · Si alguien de tu grupo (o alguien que ves) se está muriendo, te avisa: hay que actuar rápido.
/// · Si alguien muere delante de ti, lo ves: cámara lenta, su nombre y a quién deja.
/// </summary>
public class TestigosEmergencia : MonoBehaviour
{
    const float RadioSeguir = 5.5f, RadioTestigo = 26f;

    Transform jugador;
    Camera cam;
    readonly Dictionary<SaludNPC, float> avisado = new Dictionary<SaludNPC, float>();
    readonly HashSet<SaludNPC> suscritos = new HashSet<SaludNPC>();
    float relojSeguir, relojLista, relojAviso;

    // Muerte vista
    string lineaNombre, lineaDetalle;
    float horaMuerte = -100f;
    float escalaAntes = 1f;
    bool enCamaraLenta;
    GUIStyle estNombre, estDetalle;

    public static void Preparar(Transform jugador)
    {
        TestigosEmergencia t = FindAnyObjectByType<TestigosEmergencia>();
        if (t == null) t = new GameObject("TestigosEmergencia").AddComponent<TestigosEmergencia>();
        t.jugador = jugador;
    }

    bool Emergencia => GestorEmergencia.Instancia != null && GestorEmergencia.Instancia.EmergenciaIniciada;

    void Update()
    {
        if (jugador == null || CamaraMuertes.Activa) return;
        cam = Camera.main;

        relojLista += Time.unscaledDeltaTime;
        if (relojLista > 2f)
        {
            relojLista = 0f;
            foreach (SaludNPC s in FindObjectsByType<SaludNPC>())
            {
                if (s == null || !suscritos.Add(s)) continue;
                SaludNPC capturado = s;
                s.AlMorirEntidad += causa => AlMorir(capturado, causa);
            }
        }

        // Fin de la cámara lenta de una muerte vista
        if (enCamaraLenta && Time.unscaledTime - horaMuerte > 1.8f)
        {
            enCamaraLenta = false;
            if (Mathf.Approximately(Time.timeScale, 0.3f)) Time.timeScale = escalaAntes;
        }

        if (!Emergencia) return;
        relojSeguir += Time.deltaTime;
        if (relojSeguir > 1.5f) { relojSeguir = 0f; SumarSeguidores(); }
        relojAviso += Time.deltaTime;
        if (relojAviso > 0.5f) { relojAviso = 0f; AvisarPeligro(); }
    }

    // ─────────────────────────────── Te siguen ───────────────────────────────

    void SumarSeguidores()
    {
        if (AyudanteNPC.Grupo.Count >= AyudanteNPC.MaximoGrupo) return;
        SaludJugador sj = jugador.GetComponent<SaludJugador>();
        if (sj != null && !sj.EstaVivo) return;
        foreach (Collider c in Physics.OverlapSphere(jugador.position, RadioSeguir * CoordenadasFICCT.Escala, ~0, QueryTriggerInteraction.Ignore))
        {
            NPCBase n = c.GetComponentInParent<NPCBase>();
            if (n == null || !n.EstaVivo || n.NecesitaAyuda || n.EstadoActual == EstadoNPC.ASalvo || n.GetComponent<AyudanteNPC>() != null) continue;
            if (Mathf.Abs(n.transform.position.y - jugador.position.y) > 2f) continue;
            if (!Visible(n.transform.position + Vector3.up * 1.4f, 999f)) continue;
            if (Random.value > 0.3f) continue;
            AyudanteNPC a = AyudanteNPC.Reclutar(n, jugador);
            if (a != null)
            {
                string[] frases = { "¡Espera! ¡Te sigo, no sé por dónde salir!", "¡No me dejes! ¡Voy contigo!", "¿Sabes por dónde? ¡Te sigo!", "¡Vamos juntos, por favor!" };
                a.Decir(frases[Random.Range(0, frases.Length)], 0f);
                return;   // de a uno
            }
        }
    }

    // ─────────────────────────────── Se están muriendo ───────────────────────────────

    void AvisarPeligro()
    {
        foreach (SaludNPC s in suscritos)
        {
            if (s == null || !s.EstaVivo || s.PorcentajeVida > 0.45f) continue;
            NPCBase n = s.GetComponent<NPCBase>();
            bool delGrupo = s.GetComponent<AyudanteNPC>() != null;
            if (!delGrupo && !Visible(s.transform.position + Vector3.up * 1.4f, 15f)) continue;
            if (avisado.TryGetValue(s, out float t) && Time.time - t < 14f) continue;
            avisado[s] = Time.time;

            IdentidadPersona id = s.GetComponent<IdentidadPersona>();
            string quien = id != null ? id.Nombre : (n != null ? n.NombreVisible : "Alguien");
            bool mujer = id != null && id.EsMujer;
            string causa = s.UltimaCausaDano switch
            {
                TipoDano.Humo or TipoDano.Asfixia => $"se está asfixiando. ¡Sácal{(mujer ? "a" : "o")} del humo!",
                TipoDano.Fuego => "se está quemando. ¡Aléjal" + (mujer ? "a" : "o") + " del fuego o usa el extintor!",
                TipoDano.Electrico => "se está electrocutando. ¡Aléjal" + (mujer ? "a" : "o") + " del cable!",
                _ => $"está muy mal herid{(mujer ? "a" : "o")}. ¡Ayúdal{(mujer ? "a" : "o")} rápido!",
            };
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion($"{quien} {causa}", TipoIndicacion.PeligroCritico, 4.5f);
            AyudanteNPC a = s.GetComponent<AyudanteNPC>();
            if (a != null) a.Decir(s.UltimaCausaDano == TipoDano.Humo ? "*cof* *cof* … no… no puedo respirar…" : "¡Ayúdame, por favor!", 0f);
            PersonaAnimada pa = PersonaAnimada.De(s);
            if (pa != null && (s.UltimaCausaDano == TipoDano.Humo || s.UltimaCausaDano == TipoDano.Asfixia)) pa.Toser();
        }
    }

    // ─────────────────────────────── Lo ves morir ───────────────────────────────

    void AlMorir(SaludNPC s, TipoDano causa)
    {
        if (s == null || CamaraMuertes.Activa || cam == null) return;
        SaludJugador sj = jugador != null ? jugador.GetComponent<SaludJugador>() : null;
        if (sj == null || !sj.EstaVivo) return;
        if (!Visible(s.transform.position + Vector3.up * 1.2f, RadioTestigo)) return;

        IdentidadPersona id = s.GetComponent<IdentidadPersona>();
        lineaNombre = id != null ? id.Nombre : s.gameObject.name;
        string causaTxt = IdentidadPersona.Causa(causa).ToLowerInvariant();
        string arma = RegistroBajas.ArmaDe(s.UltimoDano);
        if (arma != null) causaTxt = arma == "extintor" ? "asfixiad" + (id != null && id.EsMujer ? "a" : "o") + " por tu extintor" : "por tu golpe";
        lineaDetalle = (id != null && !string.IsNullOrEmpty(id.Situacion) ? id.Situacion + "  ·  " : "") + Mayus(causaTxt) +
                       (id != null && !string.IsNullOrEmpty(id.Deja) ? "\n" + id.Deja : "");
        horaMuerte = Time.unscaledTime;

        // Cámara lenta un momento: la ves caer
        if (!enCamaraLenta && Time.timeScale > 0.5f)
        {
            escalaAntes = Time.timeScale;
            Time.timeScale = 0.3f;
            enCamaraLenta = true;
        }
        ControladorPrimeraPersona fp = jugador.GetComponent<ControladorPrimeraPersona>();
        if (fp != null) fp.AplicarSacudida(1.5f, 0.6f);
    }

    static string Mayus(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);

    /// <summary>¿Lo tienes en pantalla y sin paredes en medio?</summary>
    bool Visible(Vector3 punto, float maxDist)
    {
        if (cam == null) return false;
        Vector3 o = cam.transform.position;
        Vector3 d = punto - o;
        if (d.magnitude > maxDist * CoordenadasFICCT.Escala) return false;
        Vector3 vp = cam.WorldToViewportPoint(punto);
        if (vp.z <= 0f || vp.x < 0.05f || vp.x > 0.95f || vp.y < 0.05f || vp.y > 0.95f) return false;
        foreach (RaycastHit h in Physics.RaycastAll(o, d.normalized, d.magnitude - 0.3f, ~0, QueryTriggerInteraction.Ignore))
        {
            Collider c = h.collider;
            if (c.attachedRigidbody != null || c is CharacterController || c.GetComponentInParent<NPCBase>() != null) continue;
            if (c.gameObject.name.StartsWith("Vidrio")) continue;
            return false;
        }
        return true;
    }
}
