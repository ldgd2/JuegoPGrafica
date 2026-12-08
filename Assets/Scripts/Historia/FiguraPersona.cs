using UnityEngine;

/// <summary>
/// Construye una figura humana sencilla con primitivas (piernas, torso, brazos, cabeza y pelo),
/// sin colisionadores, con los colores de una <see cref="IdentidadPersona"/>.
/// El origen de la figura está en los pies y mide ~1.75 m.
/// </summary>
public static class FiguraPersona
{
    /// <summary>Persona 3D animada (modelos de Resources/Personas); si faltan, figura de primitivas.</summary>
    public static Transform Construir(Transform padre, IdentidadPersona id)
    {
        PersonaAnimada p = PersonaAnimada.Construir(padre, id);
        if (p != null) return p.transform;
        return Construir(padre, id.ColorRopa, id.ColorPiel, id.ColorPelo, id.EsMujer, id.Rol.StartsWith("Docente"));
    }

    public static Transform Construir(Transform padre, Color ropa, Color piel, Color pelo, bool mujer, bool docente)
    {
        Transform raiz = new GameObject("Figura").transform;
        raiz.SetParent(padre, false);

        Color pantalon = docente ? new Color(0.12f, 0.12f, 0.14f) : new Color(0.14f, 0.18f, 0.32f);
        Color zapatos = new Color(0.08f, 0.07f, 0.07f);

        // Piernas
        Parte(raiz, PrimitiveType.Capsule, new Vector3(-0.1f, 0.45f, 0f), new Vector3(0.15f, 0.45f, 0.15f), pantalon);
        Parte(raiz, PrimitiveType.Capsule, new Vector3(0.1f, 0.45f, 0f), new Vector3(0.15f, 0.45f, 0.15f), pantalon);
        Parte(raiz, PrimitiveType.Cube, new Vector3(-0.1f, 0.04f, 0.04f), new Vector3(0.12f, 0.08f, 0.24f), zapatos);
        Parte(raiz, PrimitiveType.Cube, new Vector3(0.1f, 0.04f, 0.04f), new Vector3(0.12f, 0.08f, 0.24f), zapatos);

        // Torso
        Parte(raiz, PrimitiveType.Capsule, new Vector3(0f, 1.18f, 0f), new Vector3(mujer ? 0.36f : 0.42f, 0.34f, 0.24f), ropa);
        if (docente)
        {
            // Saco abierto: dos solapas oscuras
            Parte(raiz, PrimitiveType.Cube, new Vector3(-0.1f, 1.2f, 0.1f), new Vector3(0.12f, 0.5f, 0.06f), ropa * 0.6f);
            Parte(raiz, PrimitiveType.Cube, new Vector3(0.1f, 1.2f, 0.1f), new Vector3(0.12f, 0.5f, 0.06f), ropa * 0.6f);
        }

        // Brazos
        Transform bi = Parte(raiz, PrimitiveType.Capsule, new Vector3(-0.27f, 1.17f, 0f), new Vector3(0.11f, 0.32f, 0.11f), ropa * 0.92f);
        Transform bd = Parte(raiz, PrimitiveType.Capsule, new Vector3(0.27f, 1.17f, 0f), new Vector3(0.11f, 0.32f, 0.11f), ropa * 0.92f);
        bi.localRotation = Quaternion.Euler(0f, 0f, -6f);
        bd.localRotation = Quaternion.Euler(0f, 0f, 6f);
        Parte(raiz, PrimitiveType.Sphere, new Vector3(-0.29f, 0.86f, 0f), Vector3.one * 0.1f, piel);
        Parte(raiz, PrimitiveType.Sphere, new Vector3(0.29f, 0.86f, 0f), Vector3.one * 0.1f, piel);

        // Cuello, cabeza y pelo
        Parte(raiz, PrimitiveType.Cylinder, new Vector3(0f, 1.5f, 0f), new Vector3(0.1f, 0.05f, 0.1f), piel);
        Parte(raiz, PrimitiveType.Sphere, new Vector3(0f, 1.64f, 0.01f), new Vector3(0.21f, 0.25f, 0.23f), piel);
        Parte(raiz, PrimitiveType.Sphere, new Vector3(0f, 1.7f, -0.015f), new Vector3(0.23f, 0.17f, 0.24f), pelo);
        if (mujer)
        {
            Parte(raiz, PrimitiveType.Capsule, new Vector3(0f, 1.52f, -0.09f), new Vector3(0.2f, 0.17f, 0.08f), pelo);
        }

        // Ojos
        Parte(raiz, PrimitiveType.Sphere, new Vector3(-0.045f, 1.66f, 0.115f), Vector3.one * 0.03f, new Color(0.05f, 0.05f, 0.05f));
        Parte(raiz, PrimitiveType.Sphere, new Vector3(0.045f, 1.66f, 0.115f), Vector3.one * 0.03f, new Color(0.05f, 0.05f, 0.05f));

        return raiz;
    }

    static Transform Parte(Transform padre, PrimitiveType tipo, Vector3 pos, Vector3 escala, Color color)
    {
        GameObject go = GameObject.CreatePrimitive(tipo);
        Object.Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(padre, false);
        go.transform.localPosition = pos;
        go.transform.localScale = escala;
        ObjetoLanzable.Pintar(go, color);
        return go.transform;
    }

    /// <summary>
    /// Reemplaza la cápsula de un NPC por la figura. Se coloca dentro del "Cuerpo" (para que siga
    /// el rebote de pasos y las inclinaciones), compensando su escala no uniforme.
    /// </summary>
    public static void VestirNPC(GameObject npc, IdentidadPersona id)
    {
        Transform cuerpo = npc.transform.childCount > 0 ? npc.transform.GetChild(0) : npc.transform;
        Renderer capsula = cuerpo.GetComponent<Renderer>();
        if (capsula != null) capsula.enabled = false;

        Transform ancla = new GameObject("FiguraAncla").transform;
        ancla.SetParent(cuerpo, false);
        Vector3 s = cuerpo.lossyScale;
        Vector3 sr = npc.transform.lossyScale;
        ancla.localScale = new Vector3(sr.x / Mathf.Max(0.001f, s.x), sr.y / Mathf.Max(0.001f, s.y), sr.z / Mathf.Max(0.001f, s.z));
        // Pies del NPC = origen del objeto raíz.
        ancla.position = npc.transform.position;
        ancla.rotation = npc.transform.rotation;
        Transform figura = Construir(ancla, id);

        // El modelo animado ya "camina": se quita el rebote artificial del cuerpo.
        if (figura != null && figura.GetComponent<PersonaAnimada>() != null)
        {
            MotorMovimientoNavMesh motor = npc.GetComponent<MotorMovimientoNavMesh>();
            if (motor != null) motor.InicializarCuerpoVisual(cuerpo, 0f, 3f);
        }
    }
}
