using UnityEngine;

/// <summary>
/// Objeto interactuable en pared: Pulsador manual de alarma de incendio.
/// Al presionar [E], dispara inmediatamente la emergencia en todo el edificio y notifica a <see cref="MisionPulsadorAlarma"/>.
/// </summary>
public class PulsadorAlarma : ObjetoInteractuableBase
{
    [Header("Pulsador de Alarma")]
    [SerializeField] Transform palancaVisual;
    [SerializeField] AudioSource sonidoSirenaLocal;
    [SerializeField] MisionPulsadorAlarma misionAsociada;

    public bool Activado => yaUsado;

    void Reset()
    {
        verboAccion = "Activar";
        nombreObjeto = "pulsador de alarma de incendio";
        usoUnico = true;
    }

    protected override string ObtenerTextoNoDisponible(InteractorJugador interactor)
    {
        return yaUsado ? "Alarma de incendio ya activada" : string.Empty;
    }

    protected override void EjecutarInteraccion(InteractorJugador interactor)
    {
        if (palancaVisual != null)
        {
            palancaVisual.localRotation = Quaternion.Euler(35f, 0f, 0f);
        }

        if (sonidoSirenaLocal != null)
        {
            sonidoSirenaLocal.Play();
        }

        if (GestorEmergencia.Instancia != null && !GestorEmergencia.Instancia.EmergenciaIniciada)
        {
            GestorEmergencia.Instancia.IniciarEmergencia();
        }

        if (misionAsociada == null)
        {
            misionAsociada = FindAnyObjectByType<MisionPulsadorAlarma>();
        }

        if (misionAsociada != null)
        {
            misionAsociada.NotificarPulsadorActivado();
        }
        else
        {
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                "¡Pulsador de alarma activado! Evacúa hacia el patio.",
                TipoIndicacion.Advertencia,
                4f);
        }
    }
}

/// <summary>
/// Misión extra: activar manualmente un pulsador de alarma para alertar al edificio.
/// </summary>
public class MisionPulsadorAlarma : MisionBase
{
    void Reset()
    {
        tituloMision = "Activar pulsador de alarma";
        descripcionMision = "Localiza un pulsador de emergencia en el pasillo y actívalo con [E].";
        esObligatoriaParaExito = false;
    }

    public void NotificarPulsadorActivado()
    {
        CompletarMision();
    }

    public override string ObtenerProgresoTexto()
    {
        return EstaCompletada ? "1/1" : "0/1";
    }
}
