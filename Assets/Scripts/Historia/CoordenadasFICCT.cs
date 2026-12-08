using UnityEngine;

/// <summary>
/// Convierte coordenadas del modelo de Blender (X, Y en planta; Z hacia arriba) a coordenadas del mundo en Unity,
/// sin importar dónde, con qué rotación o escala se haya colocado FICCT_Edificio en la escena.
/// Se calcula una transformación afín a partir de 4 objetos del modelo cuya posición en Blender se conoce.
///
/// Alturas de piso (Z en Blender): P1 = 1.48, P2 = 10.60, P3 = 22.86, P4 = 35.00.
/// </summary>
public static class CoordenadasFICCT
{
    public const float PisoP1 = 1.48f;
    public const float PisoP2 = 10.60f;
    public const float PisoP3 = 22.86f;
    public const float PisoP4 = 35.00f;

    static readonly string[] nombresReferencia =
    {
        "Extintor_P1_03_Entrada",
        "Extintor_P2_02_EscaleraEmerg",
        "Luminaria_Normal_P1_09",
        "Luminaria_Normal_P3_01",
    };

    static readonly Vector3[] posicionesBlender =
    {
        new Vector3(2.2f, -48.9f, 2.08f),
        new Vector3(14.0f, 12.2f, 11.2f),
        new Vector3(-18.5f, 43.2f, 6.07f),
        new Vector3(5.0f, -36.0f, 34.63f),
    };

    static Matrix4x4 matriz = Matrix4x4.identity;

    public static bool Listo { get; private set; }

    public static bool Inicializar(GameObject edificio)
    {
        Listo = false;
        if (edificio == null)
        {
            return false;
        }

        Vector3[] u = new Vector3[4];
        for (int i = 0; i < 4; i++)
        {
            Transform t = BuscarHijo(edificio.transform, nombresReferencia[i]);
            if (t == null)
            {
                Debug.LogError($"CoordenadasFICCT: no se encontró '{nombresReferencia[i]}' en {edificio.name}.");
                return false;
            }
            u[i] = t.position;
        }

        Vector3[] b = posicionesBlender;
        Matrix4x4 mb = Matrix4x4.identity;
        Matrix4x4 mu = Matrix4x4.identity;
        for (int i = 1; i < 4; i++)
        {
            Vector3 db = b[i] - b[0];
            Vector3 du = u[i] - u[0];
            mb.SetColumn(i - 1, new Vector4(db.x, db.y, db.z, 0f));
            mu.SetColumn(i - 1, new Vector4(du.x, du.y, du.z, 0f));
        }

        Matrix4x4 a = mu * mb.inverse;
        Vector3 t0 = u[0] - a.MultiplyVector(b[0]);
        a.SetColumn(3, new Vector4(t0.x, t0.y, t0.z, 1f));
        a.SetRow(3, new Vector4(0f, 0f, 0f, 1f));
        matriz = a;
        Listo = true;
        return true;
    }

    /// <summary>Punto de Blender (x, y en planta, z altura) → mundo Unity.</summary>
    public static Vector3 B(float x, float y, float z) => matriz.MultiplyPoint3x4(new Vector3(x, y, z));

    /// <summary>Dirección de Blender → dirección en Unity (normalizada).</summary>
    public static Vector3 Direccion(float x, float y, float z) => matriz.MultiplyVector(new Vector3(x, y, z)).normalized;

    /// <summary>Tamaño de una caja alineada en Blender → tamaño en Unity (valores absolutos).</summary>
    public static Vector3 Tamano(float x, float y, float z)
    {
        Vector3 v = matriz.MultiplyVector(new Vector3(x, 0f, 0f));
        Vector3 w = matriz.MultiplyVector(new Vector3(0f, y, 0f));
        Vector3 h = matriz.MultiplyVector(new Vector3(0f, 0f, z));
        return new Vector3(
            Mathf.Abs(v.x) + Mathf.Abs(w.x) + Mathf.Abs(h.x),
            Mathf.Abs(v.y) + Mathf.Abs(w.y) + Mathf.Abs(h.y),
            Mathf.Abs(v.z) + Mathf.Abs(w.z) + Mathf.Abs(h.z));
    }

    /// <summary>Mundo Unity → punto de Blender (inversa de <see cref="B"/>).</summary>
    public static Vector3 ABlender(Vector3 mundo) => matriz.inverse.MultiplyPoint3x4(mundo);

    /// <summary>Metros de Unity por metro del modelo (si el edificio se escaló en la escena).</summary>
    public static float Escala => matriz.MultiplyVector(new Vector3(1f, 0f, 0f)).magnitude;

    /// <summary>Rotación de Unity para algo que en Blender gira 'yaw' grados (alrededor de Z) y mira a +X local.</summary>
    public static Quaternion Rotacion(float yawGrados)
    {
        float r = yawGrados * Mathf.Deg2Rad;
        Vector3 x = Direccion(Mathf.Cos(r), Mathf.Sin(r), 0f);
        Vector3 y = Direccion(-Mathf.Sin(r), Mathf.Cos(r), 0f);
        Vector3 arriba = Direccion(0f, 0f, 1f);
        // Unity: eje Z local = "y" de Blender, eje Y local = arriba. El X local queda en ±x (simétrico para cajas).
        return Quaternion.LookRotation(y, arriba);
    }

    /// <summary>Piso (1..4) de un punto expresado en Blender.</summary>
    public static int PisoDeZ(float zBlender)
    {
        if (zBlender > PisoP4 - 0.6f) return 4;
        if (zBlender > PisoP3 - 0.6f) return 3;
        if (zBlender > PisoP2 - 0.6f) return 2;
        return 1;
    }

    /// <summary>Altura (Y Unity) del piso indicado.</summary>
    public static float AlturaUnityPiso(float zBlender) => B(0f, 0f, zBlender).y;

    /// <summary>Devuelve 1..4 según la altura en Unity, o 0 si está afuera/bajo el P1.</summary>
    public static int PisoDeAltura(float yUnity)
    {
        if (yUnity > AlturaUnityPiso(PisoP4) - 0.6f) return 4;
        if (yUnity > AlturaUnityPiso(PisoP3) - 0.6f) return 3;
        if (yUnity > AlturaUnityPiso(PisoP2) - 0.6f) return 2;
        return 1;
    }

    public static Transform BuscarHijo(Transform raiz, string nombre)
    {
        foreach (Transform t in raiz.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == nombre) return t;
        }
        return null;
    }
}
