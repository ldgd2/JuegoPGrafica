using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Clase base abstracta para todos los peligros ambientales (focos de fuego, nubes de humo, etc.)
/// que afectan polimórficamente a cualquier <see cref="IDanable"/> (Jugador o NPCs) dentro de su área.
/// </summary>
public abstract class PeligroAmbientalBase : MonoBehaviour
{
    protected readonly HashSet<IDanable> objetivosDentro = new HashSet<IDanable>();

    public bool EstaActivo { get; protected set; }

    protected virtual void Update()
    {
        if (!EstaActivo)
        {
            return;
        }

        ActualizarPeligroActivo(Time.deltaTime);

        if (objetivosDentro.Count > 0)
        {
            // Iteramos sobre copia ligera o limpiamos nulos/muertos para evitar modificar la colección en medio de un evento.
            List<IDanable> lista = new List<IDanable>(objetivosDentro);
            for (int i = 0; i < lista.Count; i++)
            {
                IDanable objetivo = lista[i];
                if (objetivo == null || !objetivo.EstaVivo)
                {
                    objetivosDentro.Remove(objetivo);
                    continue;
                }

                AplicarEfectoPeligro(objetivo, Time.deltaTime);
            }
        }
    }

    protected virtual void OnTriggerEnter(Collider otro)
    {
        IDanable danable = BuscarDanable(otro);
        if (danable != null)
        {
            objetivosDentro.Add(danable);
            AlEntrarObjetivo(otro, danable);
        }
    }

    protected virtual void OnTriggerExit(Collider otro)
    {
        IDanable danable = BuscarDanable(otro);
        if (danable != null)
        {
            objetivosDentro.Remove(danable);
            AlSalirObjetivo(otro, danable);
        }
    }

    protected virtual void OnDisable()
    {
        objetivosDentro.Clear();
    }

    protected IDanable BuscarDanable(Collider col)
    {
        if (col == null) return null;
        IDanable d = col.GetComponent<IDanable>();
        return d ?? col.GetComponentInParent<IDanable>();
    }

    protected virtual void AlEntrarObjetivo(Collider col, IDanable objetivo) { }

    protected virtual void AlSalirObjetivo(Collider col, IDanable objetivo) { }

    protected virtual void ActualizarPeligroActivo(float deltaTime) { }

    /// <summary>Efecto concreto del peligro sobre cada entidad viva dentro del volumen.</summary>
    protected abstract void AplicarEfectoPeligro(IDanable objetivo, float deltaTime);
}
