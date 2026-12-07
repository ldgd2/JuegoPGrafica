using UnityEngine;

/// <summary>
/// Persona estándar de la FICCT (estudiante, docente o administrativo) que realiza actividades
/// en aulas/pasillos antes de la alarma y evacúa corriendo hacia el punto de encuentro al activarse
/// la emergencia, variando su tiempo de reacción, velocidad y ruta de salida.
/// </summary>
public class NPCEvacuador : NPCBase
{
    [Header("Comportamiento de Evacuación")]
    [Tooltip("Retraso realista antes de empezar a correr tras oír la alarma.")]
    [SerializeField] Vector2 rangoTiempoReaccion = new Vector2(0.2f, 2.2f);
    [SerializeField] bool correrDuranteEvacuacion = true;
    [SerializeField] float intervaloVerificacionRuta = 0.75f;

    float tiempoReaccionRestante;
    float temporizadorReplanificacion;

    protected override void AlSonarAlarma()
    {
        EstadoActual = EstadoNPC.Evacuando;
        tiempoReaccionRestante = Random.Range(rangoTiempoReaccion.x, rangoTiempoReaccion.y);

        // Ligero impulso de adrenalina individual usando el sistema polimórfico de modificadores
        float factorAdrenalina = Random.Range(0.95f, 1.15f);
        motor.AgregarModificador(new ModificadorVelocidadPanico(factorAdrenalina, paralizado: false));
    }

    protected override void ActualizarEnEmergencia()
    {
        if (tiempoReaccionRestante > 0f)
        {
            tiempoReaccionRestante -= Time.deltaTime;
            if (tiempoReaccionRestante <= 0f)
            {
                DirigirseASalidaOPatio(correrDuranteEvacuacion);
            }
            return;
        }

        temporizadorReplanificacion -= Time.deltaTime;
        if (temporizadorReplanificacion <= 0f)
        {
            temporizadorReplanificacion = intervaloVerificacionRuta;

            // Si un NavMeshObstacle (carve) bloqueó su camino, prueba otra salida o recalcula hacia el patio.
            if (motor.RutaBloqueadaOInvalida)
            {
                if (!pasoPorSalidaIntermedia && salidasIntermedias != null && salidasIntermedias.Length > 1)
                {
                    indiceSalidaElegida = (indiceSalidaElegida + 1) % salidasIntermedias.Length;
                }
                else
                {
                    pasoPorSalidaIntermedia = true;
                }
            }

            DirigirseASalidaOPatio(correrDuranteEvacuacion);
        }
    }
}
