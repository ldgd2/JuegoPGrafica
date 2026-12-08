using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Con poca vida el mundo pierde el color: todo en blanco y negro salvo el rojo (fuego, sangre, señales de
/// peligro), con los bordes oscuros. De vez en cuando, al azar, el tiempo se ralentiza un instante (aturdimiento)
/// sin que moleste. El efecto se apaga del todo al llegar al punto de encuentro, al morir, en la cámara de
/// muertes y en los resultados.
/// </summary>
public class EfectoSaludBaja : MonoBehaviour
{
    const float Empieza = 0.45f, Pleno = 0.15f;

    SaludJugador salud;
    Volume volumen;
    float peso;
    float proximaLentitud;
    float finLentitud = -1f;
    float escalaAntes = 1f;
    const float EscalaLenta = 0.45f;

    void Start()
    {
        salud = GetComponent<SaludJugador>();
        volumen = new GameObject("Volumen_SaludBaja").AddComponent<Volume>();
        volumen.isGlobal = true;
        volumen.priority = 400f;
        VolumeProfile perfil = ScriptableObject.CreateInstance<VolumeProfile>();

        // Blanco y negro salvo el rojo: la curva "tono vs saturación" deja el rojo (tono 0/1) y quita el resto.
        ColorCurves curvas = perfil.Add<ColorCurves>(true);
        AnimationCurve c = new AnimationCurve(
            new Keyframe(0f, 0.75f), new Keyframe(0.045f, 0.65f), new Keyframe(0.09f, 0f),
            new Keyframe(0.91f, 0f), new Keyframe(0.955f, 0.65f));
        curvas.hueVsSat.Override(new TextureCurve(c, 0.5f, true, new Vector2(0f, 1f)));

        ColorAdjustments ajuste = perfil.Add<ColorAdjustments>(true);
        ajuste.contrast.Override(18f);
        ajuste.postExposure.Override(-0.15f);
        Vignette vineta = perfil.Add<Vignette>(true);
        vineta.color.Override(Color.black);
        vineta.intensity.Override(0.45f);
        vineta.smoothness.Override(0.55f);
        volumen.profile = perfil;
        volumen.weight = 0f;

        Camera cam = Camera.main;
        if (cam != null)
        {
            UniversalAdditionalCameraData d = cam.GetUniversalAdditionalCameraData();
            if (d != null) d.renderPostProcessing = true;
        }
        proximaLentitud = Time.unscaledTime + Random.Range(10f, 18f);
    }

    /// <summary>¿El efecto debe estar apagado? (ya llegó, murió, o se muestran muertes/resultados)</summary>
    bool Apagado()
    {
        if (salud == null || !salud.EstaVivo) return true;
        if (CamaraMuertes.Activa) return true;
        GestorSimulacro g = GestorSimulacro.Instancia;
        if (g != null && g.SimulacroFinalizado) return true;
        if (SistemaRelevoJugador.SecuenciaActiva) return true;
        return false;
    }

    void Update()
    {
        bool apagado = Apagado();
        float objetivo = apagado ? 0f : Mathf.InverseLerp(Empieza, Pleno, salud.PorcentajeVida);
        // al apagarse se corta de golpe; al entrar, de a poco
        peso = apagado ? 0f : Mathf.MoveTowards(peso, objetivo, Time.unscaledDeltaTime * 0.8f);
        if (volumen != null) volumen.weight = peso;

        // Lentitud al azar (aturdimiento), poco frecuente y corta
        if (finLentitud > 0f && (Time.unscaledTime >= finLentitud || apagado))
        {
            if (Mathf.Approximately(Time.timeScale, EscalaLenta)) { Time.timeScale = escalaAntes; Time.fixedDeltaTime = 0.02f * escalaAntes; }
            finLentitud = -1f;
            proximaLentitud = Time.unscaledTime + Random.Range(9f, 22f) * Mathf.Lerp(1.6f, 1f, peso);
        }
        else if (finLentitud < 0f && !apagado && peso > 0.35f && Time.unscaledTime >= proximaLentitud && Mathf.Approximately(Time.timeScale, 1f))
        {
            if (Random.value < 0.6f)
            {
                escalaAntes = Time.timeScale;
                Time.timeScale = EscalaLenta;
                Time.fixedDeltaTime = 0.02f * EscalaLenta;
                finLentitud = Time.unscaledTime + Random.Range(0.7f, 1.5f);
            }
            else proximaLentitud = Time.unscaledTime + Random.Range(6f, 14f);
        }
    }

    void OnDestroy()
    {
        if (volumen != null) Destroy(volumen.gameObject);
        if (finLentitud > 0f && Mathf.Approximately(Time.timeScale, EscalaLenta)) { Time.timeScale = 1f; Time.fixedDeltaTime = 0.02f; }
    }
}
