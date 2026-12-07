using UnityEngine;

/// <summary>
/// Ventana de vidrio rompible en aulas, laboratorios o pasillos.
/// Al romperse con el tubo metálico estalla en fragmentos de cristal, abre paso físico
/// y ayuda a ventilar el humo cercano.
/// </summary>
public class VentanaRompible : ElementoDestructibleBase
{
    [Header("Ventilación de Humo Opcional")]
    [SerializeField] float radioVentilacionHumo = 10f;

    void Reset()
    {
        vidaMaxima = 35f;
        nombreElemento = "ventana de vidrio";
        requiereHerramientaContundente = true;
        cantidadFragmentos = 14;
        colorFragmento = new Color(0.55f, 0.86f, 0.96f, 0.65f);
        tamanoFragmento = new Vector3(0.22f, 0.24f, 0.03f);
        fuerzaExplosionFragmentos = 5.0f;
    }

    protected override void Awake()
    {
        if (vidaMaxima > 55f)
        {
            // Asegura que un solo golpe sólido del tubo (60 daño) rompa un cristal estándar
            vidaMaxima = 35f;
        }
        base.Awake();
    }

    protected override void AlRomperseCompletamente(TipoDano causa)
    {
        // Si hay una ZonaHumo cercana, notifica que romper la ventana ayuda a evacuar/ventilar
        ZonaHumo[] zonas = FindObjectsByType<ZonaHumo>();
        bool ventiloHumo = false;
        for (int i = 0; i < zonas.Length; i++)
        {
            if (zonas[i] != null && zonas[i].EstaActivo &&
                Vector3.Distance(transform.position, zonas[i].transform.position) <= radioVentilacionHumo)
            {
                ventiloHumo = true;
                break;
            }
        }

        string msg = ventiloHumo
            ? "¡Ventana rota! Entra aire fresco y tienes una vía de escape abierta."
            : "¡Cristal de ventana destrozado!";
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(msg, TipoIndicacion.Informativa, 3f);
    }
}

/// <summary>
/// Obstáculo o barricada destructible (tablones caídos, muebles trabados o escombros ligeros)
/// que bloquea el paso de una puerta o pasillo y requiere 2 golpes contundentes con el tubo para despejarse.
/// </summary>
public class ObstaculoDestructible : ElementoDestructibleBase
{
    void Reset()
    {
        vidaMaxima = 100f;
        nombreElemento = "barricada / escombros bloqueando el paso";
        requiereHerramientaContundente = true;
        cantidadFragmentos = 12;
        colorFragmento = new Color(0.54f, 0.37f, 0.21f, 1f);
        tamanoFragmento = new Vector3(0.32f, 0.14f, 0.10f);
        fuerzaExplosionFragmentos = 4.0f;
    }

    protected override void AlProcesarDano(InfoDano info, float danoAplicado)
    {
        base.AlProcesarDano(info, danoAplicado);
        if (EstaVivo)
        {
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                "¡La barricada está cediendo! Golpea una vez más con el tubo.",
                TipoIndicacion.Informativa,
                2.2f);
        }
    }

    protected override void AlRomperseCompletamente(TipoDano causa)
    {
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            "¡Obstáculo destruido! El paso quedó despejado.",
            TipoIndicacion.MisionCumplida,
            3.2f);
    }
}
