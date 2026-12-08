using UnityEngine;

/// <summary>
/// Escala de la interfaz OnGUI: todo el HUD (letras, cajas y posiciones) se dibuja en un lienzo
/// "virtual" y se agranda según la resolución, para que el texto se lea bien en cualquier pantalla.
/// Uso dentro de OnGUI: EscalaUI.Aplicar(); y luego EscalaUI.Ancho / EscalaUI.Alto en lugar de Screen.width / Screen.height.
/// </summary>
public static class EscalaUI
{
    /// <summary>Multiplicador general del tamaño del HUD (1 = tamaño original del proyecto).</summary>
    public const float Tamano = 1.3f;

    /// <summary>Resolución de referencia para los Canvas (misma escala que OnGUI, ajustada por altura).</summary>
    public static readonly Vector2 ReferenciaCanvas = new Vector2(1920f / Tamano, 1080f / Tamano);

    /// <summary>Factor de escala actual: igual al de un CanvasScaler con <see cref="ReferenciaCanvas"/> y match = altura.</summary>
    public static float Factor => Mathf.Max(0.5f, Screen.height / 1080f * Tamano);

    public static float Ancho => Screen.width / Factor;
    public static float Alto => Screen.height / Factor;

    public static void Aplicar()
    {
        float f = Factor;
        GUI.matrix = Matrix4x4.Scale(new Vector3(f, f, 1f));
    }

    public static void Restablecer()
    {
        GUI.matrix = Matrix4x4.identity;
    }

    /// <summary>Convierte un punto de pantalla (píxeles, origen abajo) a coordenadas GUI escaladas (origen arriba).</summary>
    public static Vector2 DesdePantalla(Vector3 pantalla)
    {
        float f = Factor;
        return new Vector2(pantalla.x / f, (Screen.height - pantalla.y) / f);
    }
}
