using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Permite al jugador agarrar objetos físicos sueltos con [F], llevarlos frente a la cámara
/// y lanzarlos con [Clic Derecho] para romper puertas, vidrios o barricadas.
/// Funciona con cualquier Rigidbody no cinemático de masa razonable (le añade <see cref="ObjetoLanzable"/> si falta).
/// </summary>
public class ManipuladorObjetosFisicos : MonoBehaviour
{
    [SerializeField] float alcanceAgarre = 2.6f;
    [SerializeField] float distanciaSostener = 1.4f;
    [SerializeField] float masaMaxima = 40f;
    [SerializeField] float fuerzaLanzamiento = 16f;
    [SerializeField] float fuerzaSeguimiento = 18f;
    [SerializeField] float distanciaMaximaAntesDeSoltar = 2.6f;

    Transform camara;
    ObjetoLanzable sostenido;
    ObjetoLanzable apuntado;
    bool gravedadOriginal;
    MotorMovimiento motor;
    ModificadorVelocidadCarga modificadorCarga;

    public bool SosteniendoObjeto => sostenido != null;

    void Awake()
    {
        ControladorPrimeraPersona fp = GetComponent<ControladorPrimeraPersona>();
        camara = fp != null && fp.Camara != null ? fp.Camara : (Camera.main != null ? Camera.main.transform : null);
        motor = GetComponent<MotorMovimiento>();
        modificadorCarga = new ModificadorVelocidadCarga(0.8f, permiteSprint: false);
    }

    void Update()
    {
        if (camara == null || Cursor.lockState != CursorLockMode.Locked)
        {
            return;
        }

        bool pulsoF = Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame;
        bool pulsoLanzar = Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;

        if (sostenido != null)
        {
            apuntado = null;
            if (pulsoLanzar)
            {
                Lanzar();
            }
            else if (pulsoF)
            {
                Soltar(Vector3.zero);
            }
            return;
        }

        apuntado = BuscarObjetoApuntado();
        if (pulsoF && apuntado != null)
        {
            Agarrar(apuntado);
        }
    }

    void FixedUpdate()
    {
        if (sostenido == null)
        {
            return;
        }

        Rigidbody rb = sostenido.Cuerpo;
        if (rb == null)
        {
            sostenido = null;
            return;
        }

        Vector3 objetivo = camara.position + camara.forward * distanciaSostener;
        Vector3 delta = objetivo - rb.worldCenterOfMass;

        // Si el objeto quedó atorado detrás de una pared, se suelta.
        if (delta.magnitude > distanciaMaximaAntesDeSoltar)
        {
            Soltar(Vector3.zero);
            return;
        }

        rb.linearVelocity = delta * fuerzaSeguimiento;
        rb.angularVelocity = Vector3.Lerp(rb.angularVelocity, Vector3.zero, 0.3f);
    }

    ObjetoLanzable BuscarObjetoApuntado()
    {
        Ray rayo = new Ray(camara.position, camara.forward);
        if (!Physics.SphereCast(rayo, 0.15f, out RaycastHit hit, alcanceAgarre, ~0, QueryTriggerInteraction.Ignore))
        {
            return null;
        }

        Rigidbody rb = hit.rigidbody;
        if (rb == null || rb.isKinematic || rb.mass > masaMaxima || rb.transform.IsChildOf(transform))
        {
            return null;
        }

        // No agarramos personas.
        if (rb.GetComponentInParent<NPCBase>() != null)
        {
            return null;
        }

        ObjetoLanzable lanzable = rb.GetComponent<ObjetoLanzable>();
        if (lanzable == null)
        {
            lanzable = rb.gameObject.AddComponent<ObjetoLanzable>();
        }
        return lanzable;
    }

    void Agarrar(ObjetoLanzable objeto)
    {
        sostenido = objeto;
        sostenido.EnManos = true;
        Rigidbody rb = sostenido.Cuerpo;
        gravedadOriginal = rb.useGravity;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        IgnorarColisionConJugador(true);
        if (motor != null) motor.AgregarModificador(modificadorCarga);
    }

    void Lanzar()
    {
        Vector3 impulso = camara.forward * fuerzaLanzamiento;
        ObjetoLanzable lanzado = sostenido;
        Soltar(Vector3.zero);
        if (lanzado != null && lanzado.Cuerpo != null)
        {
            lanzado.MarcarLanzado();
            lanzado.Cuerpo.linearVelocity = Vector3.zero;
            // Objetos pesados vuelan menos (pero pegan más fuerte).
            float factorMasa = Mathf.Clamp(6f / Mathf.Max(0.5f, lanzado.Cuerpo.mass), 0.35f, 1.6f);
            lanzado.Cuerpo.AddForce(impulso * factorMasa, ForceMode.VelocityChange);
            lanzado.Cuerpo.AddTorque(Random.insideUnitSphere * 2f, ForceMode.VelocityChange);
        }
    }

    void Soltar(Vector3 velocidad)
    {
        if (sostenido == null)
        {
            return;
        }

        Rigidbody rb = sostenido.Cuerpo;
        if (rb != null)
        {
            rb.useGravity = gravedadOriginal;
            rb.linearVelocity = velocidad;
        }

        // Reactivamos la colisión un instante después para que no empuje al jugador al soltarlo.
        ObjetoLanzable soltado = sostenido;
        sostenido.EnManos = false;
        sostenido = null;
        StartCoroutine(ReactivarColisionLuego(soltado));

        if (motor != null) motor.QuitarModificador(modificadorCarga);
    }

    System.Collections.IEnumerator ReactivarColisionLuego(ObjetoLanzable objeto)
    {
        yield return new WaitForSeconds(0.25f);
        if (objeto != null)
        {
            IgnorarColision(objeto, false);
        }
    }

    void IgnorarColisionConJugador(bool ignorar)
    {
        IgnorarColision(sostenido, ignorar);
    }

    void IgnorarColision(ObjetoLanzable objeto, bool ignorar)
    {
        if (objeto == null) return;
        Collider jugadorCol = GetComponent<Collider>();
        if (jugadorCol == null) return;
        foreach (Collider c in objeto.GetComponentsInChildren<Collider>())
        {
            Physics.IgnoreCollision(c, jugadorCol, ignorar);
        }
    }

    void OnGUI()
    {
        if (Cursor.lockState != CursorLockMode.Locked)
        {
            return;
        }

        string texto = null;
        if (sostenido != null)
        {
            texto = $"Llevas: {sostenido.NombreObjeto}   [Clic Der.] Lanzar   [F] Soltar";
        }
        else if (apuntado != null)
        {
            texto = $"[F] Agarrar {apuntado.NombreObjeto}";
        }

        if (texto == null)
        {
            return;
        }

        GUIStyle estilo = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 18,
            fontStyle = FontStyle.Bold
        };
        estilo.normal.textColor = Color.white;
        Rect r = new Rect(0f, Screen.height * 0.5f + 60f, Screen.width, 30f);
        GUI.color = new Color(0f, 0f, 0f, 0.7f);
        GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), texto, estilo);
        GUI.color = Color.white;
        GUI.Label(r, texto, estilo);
    }
}
