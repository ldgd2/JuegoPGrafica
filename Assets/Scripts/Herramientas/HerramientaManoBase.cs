using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Clase base abstracta y polimórfica para cualquier herramienta u objeto que el jugador
/// lleve equipado en las manos (Extintor, Tubo metálico arrancado, etc.).
/// </summary>
public abstract class HerramientaManoBase : MonoBehaviour
{
    public abstract string NombreHerramienta { get; }
    public abstract int RanuraPreferida { get; }
    public bool EstaPoseida { get; protected set; }
    public bool EstaActivaEnMano { get; private set; }

    protected Transform camaraJugador;
    protected MotorMovimiento motorJugador;
    protected GameObject modeloVisualMano;

    protected virtual void Awake()
    {
        ResolverReferenciasJugador();
    }

    protected void ResolverReferenciasJugador()
    {
        if (motorJugador == null)
        {
            motorJugador = GetComponent<MotorMovimiento>();
        }

        if (camaraJugador == null)
        {
            ControladorPrimeraPersona fp = GetComponent<ControladorPrimeraPersona>();
            if (fp != null && fp.Camara != null)
            {
                camaraJugador = fp.Camara;
            }
            else if (Camera.main != null)
            {
                camaraJugador = Camera.main.transform;
            }
        }
    }

    public virtual void AlEquiparEnMano()
    {
        ResolverReferenciasJugador();
        EstaActivaEnMano = true;
        if (modeloVisualMano != null)
        {
            modeloVisualMano.SetActive(true);
        }
    }

    public virtual void AlGuardarDeMano()
    {
        EstaActivaEnMano = false;
        DetenerUsoInmediato();
        if (modeloVisualMano != null)
        {
            modeloVisualMano.SetActive(false);
        }
    }

    /// <summary>Texto resumido para mostrar en el HUD (ej. "Extintor: 68% (4.1 L)" o "Tubo de acero [Clic Izq. golpear]").</summary>
    public abstract string ObtenerTextoEstadoHUD();

    /// <summary>Ejecutado cada frame por <see cref="GestorHerramientasJugador"/> cuando esta herramienta está en la mano activa.</summary>
    public abstract void ActualizarUsoActivo(bool botonPrincipalPresionado, bool botonPrincipalRecienPulsado, float deltaTime);

    protected virtual void DetenerUsoInmediato() { }

    /// <summary>La persona deja de tener esta herramienta (ej. queda en el cuerpo de quien murió).</summary>
    public virtual void Desposeer()
    {
        if (EstaActivaEnMano)
        {
            AlGuardarDeMano();
        }
        EstaPoseida = false;
        if (modeloVisualMano != null)
        {
            modeloVisualMano.SetActive(false);
        }
        GestorHerramientasJugador gestor = GetComponent<GestorHerramientasJugador>();
        if (gestor != null)
        {
            gestor.Quitar(this);
        }
    }
}

/// <summary>
/// Gestiona polimórficamente las herramientas equipables del jugador (ej. [1] Extintor, [2] Tubo metálico, o Rueda del ratón).
/// </summary>
public class GestorHerramientasJugador : MonoBehaviour
{
    readonly List<HerramientaManoBase> herramientas = new List<HerramientaManoBase>();
    int indiceActivo = -1;

    public HerramientaManoBase HerramientaActiva =>
        (indiceActivo >= 0 && indiceActivo < herramientas.Count) ? herramientas[indiceActivo] : null;

    public IReadOnlyList<HerramientaManoBase> HerramientasPoseidas => herramientas;

    public static GestorHerramientasJugador ObtenerOCrear(GameObject jugador)
    {
        GestorHerramientasJugador gestor = jugador.GetComponent<GestorHerramientasJugador>();
        if (gestor == null)
        {
            gestor = jugador.AddComponent<GestorHerramientasJugador>();
        }
        return gestor;
    }

    public void RegistrarYEquipar(HerramientaManoBase herramienta)
    {
        if (herramienta == null)
        {
            return;
        }

        if (!herramientas.Contains(herramienta))
        {
            herramientas.Add(herramienta);
            herramientas.Sort((a, b) => a.RanuraPreferida.CompareTo(b.RanuraPreferida));
        }

        int nuevoIndice = herramientas.IndexOf(herramienta);
        CambiarAHerramienta(nuevoIndice);
    }

    public void Quitar(HerramientaManoBase herramienta)
    {
        int idx = herramientas.IndexOf(herramienta);
        if (idx < 0)
        {
            return;
        }
        herramientas.RemoveAt(idx);
        indiceActivo = -1;
        if (herramientas.Count > 0)
        {
            CambiarAHerramienta(0);
        }
    }

    public void CambiarAHerramienta(int nuevoIndice)
    {
        if (nuevoIndice < 0 || nuevoIndice >= herramientas.Count)
        {
            return;
        }

        if (indiceActivo == nuevoIndice && herramientas[indiceActivo].EstaActivaEnMano)
        {
            return;
        }

        for (int i = 0; i < herramientas.Count; i++)
        {
            if (i != nuevoIndice && herramientas[i] != null && herramientas[i].EstaActivaEnMano)
            {
                herramientas[i].AlGuardarDeMano();
            }
        }

        indiceActivo = nuevoIndice;
        herramientas[indiceActivo].AlEquiparEnMano();
    }

    void Update()
    {
        if (herramientas.Count == 0 || Cursor.lockState != CursorLockMode.Locked)
        {
            if (HerramientaActiva != null)
            {
                HerramientaActiva.ActualizarUsoActivo(false, false, Time.deltaTime);
            }
            return;
        }

        LeerCambioDeRanura();

        if (HerramientaActiva != null)
        {
            bool presionado = Mouse.current != null && Mouse.current.leftButton.isPressed;
            bool recienPulsado = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            HerramientaActiva.ActualizarUsoActivo(presionado, recienPulsado, Time.deltaTime);
        }
    }

    void LeerCambioDeRanura()
    {
        if (herramientas.Count <= 1)
        {
            return;
        }

        if (Keyboard.current != null)
        {
            if (Keyboard.current.digit1Key.wasPressedThisFrame)
            {
                SeleccionarPorRanuraPreferida(1);
            }
            else if (Keyboard.current.digit2Key.wasPressedThisFrame)
            {
                SeleccionarPorRanuraPreferida(2);
            }
            else if (Keyboard.current.qKey.wasPressedThisFrame)
            {
                CambiarAHerramienta((indiceActivo + 1) % herramientas.Count);
            }
        }

        if (Mouse.current != null)
        {
            float scroll = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.1f)
            {
                int dir = scroll > 0f ? 1 : -1;
                int sig = (indiceActivo + dir + herramientas.Count) % herramientas.Count;
                CambiarAHerramienta(sig);
            }
        }
    }

    void SeleccionarPorRanuraPreferida(int ranura)
    {
        for (int i = 0; i < herramientas.Count; i++)
        {
            if (herramientas[i] != null && herramientas[i].RanuraPreferida == ranura)
            {
                CambiarAHerramienta(i);
                return;
            }
        }
    }
}
