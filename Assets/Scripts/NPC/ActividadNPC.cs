using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum TipoActividad { AlumnoEnClase, DocenteEnClase, Caminante, Charla, Sentado }

/// <summary>
/// Lo que hace una persona antes de la emergencia: estar sentado en clase tomando apuntes,
/// dictar la clase frente a la pizarra, caminar entre aulas/pisos, charlar en grupo o sentarse en una banca.
/// Al sonar la alarma (o si ve fuego cerca) se levanta y el NPC sigue con su lógica de evacuación.
/// </summary>
public class ActividadNPC : MonoBehaviour
{
    /// <summary>Puntos de interés (Unity) por los que pasean los caminantes: cafetería, fotocopias, bancas, aulas…</summary>
    public static readonly List<Vector3> PuntosInteres = new List<Vector3>();
    static readonly HashSet<MuebleFisico> ocupados = new HashSet<MuebleFisico>();

    public TipoActividad Tipo;
    public AulaAmb Aula;
    public Vector3 Punto;              // charla / sentado: dónde
    public Vector3 MirarHacia;         // charla / sentado: hacia dónde mira
    public bool Escribiendo;

    public bool Activa { get; private set; }

    NPCBase npc;
    MotorMovimientoNavMesh motor;
    PersonaAnimada persona;
    NavMeshAgent agente;
    MuebleFisico pupitre;
    bool pupitreEraCinematico;
    readonly List<Collider> ignorados = new List<Collider>();

    bool sentado;
    bool yendo;
    float temporizador;
    float proximoControlFuego;
    float proximoGesto;
    int ladoDocente = 1;

    public static void Reiniciar()
    {
        ocupados.Clear();
        PuntosInteres.Clear();
    }

    public void Iniciar(NPCBase n, MotorMovimientoNavMesh m)
    {
        npc = n;
        motor = m;
        agente = m != null ? m.Agente : null;
        persona = PersonaAnimada.De(this);
        Activa = true;
        temporizador = Random.Range(0.5f, 3f);
        proximoGesto = Time.time + Random.Range(2f, 8f);

        switch (Tipo)
        {
            case TipoActividad.AlumnoEnClase:
                if (!SentarEnPupitre()) Tipo = TipoActividad.Caminante;
                break;
            case TipoActividad.Sentado:
                if (Punto != Vector3.zero) SentarEn(Punto, MirarHacia - Punto, Escribiendo);
                break;
            case TipoActividad.Charla:
                IrA(Punto, 0.3f);
                break;
            case TipoActividad.DocenteEnClase:
                IrA(PuntoDocente(), 0.25f);
                break;
        }
    }

    public void Tick()
    {
        if (!Activa) return;
        if (persona == null) persona = PersonaAnimada.De(this);

        // Ve fuego cerca antes de que suene la alarma: no espera a nadie.
        if (Time.time >= proximoControlFuego)
        {
            proximoControlFuego = Time.time + 0.8f + Random.value * 0.4f;
            if (SistemaFuego.HayFuegoCerca(transform.position, sentado ? 7f : 9f))
            {
                Interrumpir();
                if (npc != null) npc.EvacuarPorSuCuenta(true);
                return;
            }
        }

        switch (Tipo)
        {
            case TipoActividad.AlumnoEnClase: TickAlumno(); break;
            case TipoActividad.DocenteEnClase: TickDocente(); break;
            case TipoActividad.Caminante: TickCaminante(); break;
            case TipoActividad.Charla: TickCharla(); break;
            case TipoActividad.Sentado: TickSentado(); break;
        }
    }

    /// <summary>Se levanta y libera todo: a partir de aquí manda la lógica de emergencia del NPC.</summary>
    public void Interrumpir()
    {
        if (!Activa) return;
        Activa = false;
        Levantarse();
        enabled = false;
    }

    void OnDestroy()
    {
        if (pupitre != null) ocupados.Remove(pupitre);
    }

    // ─────────────────────────────── Tipos ───────────────────────────────

    void TickAlumno()
    {
        if (!sentado || persona == null) return;
        temporizador -= Time.deltaTime;
        if (temporizador > 0f) return;
        // Alterna: escribe, mira al frente, a veces levanta la mano o mira al de al lado.
        temporizador = Random.Range(4f, 12f);
        float r = Random.value;
        persona.Sentar(true, r < 0.55f);
        if (r > 0.93f) persona.Gesto("Wave", 0.8f);
    }

    void TickDocente()
    {
        if (Aula == null) { TickCaminante(); return; }
        if (yendo)
        {
            if (motor.HaLlegadoADestino || motor.RutaBloqueadaOInvalida)
            {
                yendo = false;
                temporizador = Random.Range(5f, 12f);
            }
            return;
        }
        // De frente a los alumnos (o a la pizarra cuando escribe)
        bool escribe = temporizador < 2.5f && (ladoDocente & 2) != 0;
        Vector3 frente = FrenteAula();
        Mirar(escribe ? frente : -frente);
        if (persona != null && Time.time >= proximoGesto)
        {
            proximoGesto = Time.time + Random.Range(2.5f, 6f);
            if (escribe) persona.Gesto("Interact", 0.7f);
            else persona.Explicar();
        }
        temporizador -= Time.deltaTime;
        if (temporizador <= 0f)
        {
            ladoDocente++;
            IrA(PuntoDocente(), 0.25f);
        }
    }

    void TickCaminante()
    {
        if (yendo)
        {
            if (motor.HaLlegadoADestino || motor.RutaBloqueadaOInvalida)
            {
                yendo = false;
                temporizador = Random.Range(3f, 12f);
                if (persona != null && Random.value < 0.25f) persona.Gesto("Wave", 0.9f);
            }
            return;
        }
        temporizador -= Time.deltaTime;
        if (temporizador > 0f) return;

        Vector3 destino;
        if (PuntosInteres.Count > 0 && Random.value < 0.85f)
        {
            // 75 %: algo de su mismo piso; si no, sube o baja
            int piso = CoordenadasFICCT.PisoDeAltura(transform.position.y);
            List<Vector3> mismo = new List<Vector3>();
            foreach (Vector3 p in PuntosInteres) if (CoordenadasFICCT.PisoDeAltura(p.y) == piso) mismo.Add(p);
            destino = mismo.Count > 0 && Random.value < 0.75f ? mismo[Random.Range(0, mismo.Count)] : PuntosInteres[Random.Range(0, PuntosInteres.Count)];
        }
        else
        {
            Vector2 c = Random.insideUnitCircle * 10f;
            destino = transform.position + new Vector3(c.x, 0f, c.y);
        }
        if (NavMesh.SamplePosition(destino + Random.insideUnitSphere * 1.2f, out NavMeshHit hit, 3f, NavMesh.AllAreas))
        {
            IrA(hit.position, 0.6f);
        }
        else temporizador = 1f;
    }

    void TickCharla()
    {
        if (yendo)
        {
            if (motor.HaLlegadoADestino || motor.RutaBloqueadaOInvalida) yendo = false;
            return;
        }
        Mirar(MirarHacia - transform.position);
        if (persona != null && Time.time >= proximoGesto)
        {
            proximoGesto = Time.time + Random.Range(3f, 9f);
            if (Random.value < 0.7f) persona.Explicar();
            else persona.Gesto("Wave", 0.7f);
        }
    }

    void TickSentado()
    {
        if (!sentado || persona == null) return;
        temporizador -= Time.deltaTime;
        if (temporizador > 0f) return;
        temporizador = Random.Range(6f, 15f);
        persona.Sentar(true, Escribiendo && Random.value < 0.7f);
    }

    // ─────────────────────────────── Sentarse ───────────────────────────────

    bool SentarEnPupitre()
    {
        if (Aula == null) return false;
        Vector3 frente = FrenteAula();
        MuebleFisico mejor = null;
        float mejorPuntaje = float.MaxValue;
        foreach (MuebleFisico m in FindObjectsByType<MuebleFisico>())
        {
            if (m == null || ocupados.Contains(m)) continue;
            if (m.Tipo != TipoMueble.Pupitre && !(Aula.lab && m.Tipo == TipoMueble.Mesa)) continue;
            Vector3 c = m.LimitesMundo.center;
            if (!AmbientacionFICCT.DentroDe(Aula, c, -0.2f)) continue;
            // preferimos pupitres cercanos a donde apareció (reparte a los alumnos por el aula)
            float puntaje = (c - transform.position).sqrMagnitude + Random.value * 6f;
            if (puntaje < mejorPuntaje) { mejorPuntaje = puntaje; mejor = m; }
        }
        if (mejor == null) return false;

        pupitre = mejor;
        ocupados.Add(mejor);
        Bounds b = mejor.LimitesMundo;
        float suelo = CoordenadasFICCT.AlturaUnityPiso(AmbientacionFICCT.PisoZ(Aula.piso));
        // El asiento queda del lado opuesto a la pizarra.
        float fondo = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(frente.x), 0f, Mathf.Abs(frente.z))));
        Vector3 asiento = new Vector3(b.center.x, suelo, b.center.z) - frente * Mathf.Clamp(fondo * 0.45f, 0.15f, 0.4f);

        Rigidbody rb = mejor.GetComponent<Rigidbody>();
        if (rb != null) { pupitreEraCinematico = rb.isKinematic; rb.isKinematic = true; }
        IgnorarColisiones(mejor.gameObject, true);
        SentarEn(asiento, frente, Random.value < 0.6f);
        return true;
    }

    void SentarEn(Vector3 posicion, Vector3 mirar, bool escribiendo)
    {
        if (agente != null && agente.enabled) agente.enabled = false;
        transform.position = posicion;
        // Bancas, sillas y mesas con física que quedan pegadas al cuerpo: no se empujan.
        foreach (Collider c in Physics.OverlapSphere(posicion + Vector3.up * 0.6f, 0.9f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (c.attachedRigidbody == null || c.attachedRigidbody.isKinematic || c.transform.IsChildOf(transform)) continue;
            if (pupitre != null && c.transform.IsChildOf(pupitre.transform)) continue;
            IgnorarColisiones(c.gameObject, true);
        }
        mirar.y = 0f;
        if (mirar.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(mirar.normalized, Vector3.up);
        sentado = true;
        if (persona == null) persona = PersonaAnimada.De(this);
        if (persona != null && persona.PuedeSentarse) persona.Sentar(true, escribiendo);
        temporizador = Random.Range(3f, 10f);
    }

    void Levantarse()
    {
        if (persona != null && persona.Sentado) persona.Sentar(false);
        if (pupitre != null)
        {
            Rigidbody rb = pupitre.GetComponent<Rigidbody>();
            if (rb != null) rb.isKinematic = pupitreEraCinematico;
            ocupados.Remove(pupitre);
        }
        // Tras un rato dejamos de ignorar las colisiones (ya se alejó del pupitre).
        if (ignorados.Count > 0) Invoke(nameof(RestaurarColisiones), 3f);

        if (sentado && agente != null && !agente.enabled)
        {
            Vector3 p = transform.position;
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 2.5f, NavMesh.AllAreas)) p = hit.position;
            agente.enabled = true;
            agente.Warp(p);
        }
        sentado = false;
        yendo = false;
        if (motor != null && agente != null && agente.enabled && agente.isOnNavMesh) agente.isStopped = false;
    }

    void IgnorarColisiones(GameObject otro, bool ignorar)
    {
        Collider[] mios = GetComponentsInChildren<Collider>();
        foreach (Collider c in otro.GetComponentsInChildren<Collider>())
        {
            foreach (Collider m in mios) Physics.IgnoreCollision(c, m, ignorar);
            if (ignorar) ignorados.Add(c);
        }
    }

    void RestaurarColisiones()
    {
        Collider[] mios = GetComponentsInChildren<Collider>();
        foreach (Collider c in ignorados)
        {
            if (c == null) continue;
            foreach (Collider m in mios) if (m != null) Physics.IgnoreCollision(c, m, false);
        }
        ignorados.Clear();
    }

    // ─────────────────────────────── Utilidades ───────────────────────────────

    void IrA(Vector3 destino, float parada)
    {
        if (motor == null) return;
        if (NavMesh.SamplePosition(destino, out NavMeshHit hit, 2.5f, NavMesh.AllAreas)) destino = hit.position;
        yendo = motor.IrADestino(destino, parada);
        if (!yendo) temporizador = 2f;
    }

    void Mirar(Vector3 dir)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) return;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir.normalized, Vector3.up), Time.deltaTime * 3f);
    }

    Vector3 FrenteAula() => Aula != null ? CoordenadasFICCT.Direccion(Aula.frente[0], Aula.frente[1], 0f) : transform.forward;

    /// <summary>Un punto frente a la pizarra (camina de un lado al otro mientras explica).</summary>
    Vector3 PuntoDocente()
    {
        Vector3 frente = FrenteAula();
        Vector3 lateral = Vector3.Cross(Vector3.up, frente).normalized;
        float z = AmbientacionFICCT.PisoZ(Aula.piso);
        Vector3 pizarra = CoordenadasFICCT.B(Aula.pizarra[0], Aula.pizarra[1], z);
        float desp = (ladoDocente % 3 - 1) * Random.Range(1.2f, 2.4f);
        return pizarra - frente * Random.Range(1.3f, 2f) + lateral * desp;
    }
}
