using UnityEngine;

/// <summary>
/// Misión extra: rescatar al Decano de la FICCT (Ing. Peinado) de su oficina en Planta Baja
/// y acompañarlo hasta el Punto de Encuentro en el patio (+100 puntos).
/// </summary>
public class MisionSalvarDecano : MisionBase
{
    void Reset()
    {
        tituloMision = "Rescatar al Decano";
        descripcionMision = "Ve a la Oficina del Decano en Planta Baja, rescátalo [E] y llévalo al patio (+100 pts).";
        esObligatoriaParaExito = false;
    }

    public void NotificarDecanoASalvo()
    {
        CompletarMision();
    }

    public override string ObtenerProgresoTexto()
    {
        return EstaCompletada ? "1/1 (+100 pts)" : "0/1 (+100 pts)";
    }
}
