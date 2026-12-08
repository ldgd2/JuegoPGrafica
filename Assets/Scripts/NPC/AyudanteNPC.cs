using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum OrdenAyudante
{
    Seguir,
    Esperar,
    IrA,
    ForzarPuerta,
    Golpear,
    Recoger,
    Apagar,
    Rescatar,
    Escoltar,
    Curar
}

/// <summary>
/// Convierte a un NPC en compañero del jugador que obedece órdenes:
/// seguirlo, esperar, ir a un punto, forzar puertas trabadas ENTRE VARIOS, derribar escombros/paredes,
/// recoger y lanzar objetos, sofocar fuegos pequeños y llevar heridos al patio.
/// Si se le manda a un lugar peligroso (humo, fuego, derrumbes) puede morir.
/// </summary>
[RequireComponent(typeof(NPCBase))]
public class AyudanteNPC : MonoBehaviour
{
    public const int MaximoGrupo = 5;
    public static readonly List<AyudanteNPC> Grupo = new List<AyudanteNPC>();

    NPCBase npc;
    IdentidadPersona identidad;
    InventarioPersona inventario;
    MotorMovimientoNavMesh motor;
    Transform jugador;
    Transform cuerpoVisual;
    Quaternion rotCuerpoOriginal;

    public OrdenAyudante Orden { get; private set; } = OrdenAyudante.Seguir;
    public NPCBase Npc => npc;
    public bool Cargando => cargado != null;

    Vector3 puntoDestino;
    PuertaAtascada puerta;
    IDanable objetivoGolpe;
    Collider colliderObjetivo;
    Fuego fuego;
    ObjetoLanzable objeto;
    NPCBase herido;

    ObjetoLanzable cargado;
    readonly List<Collider> collidersCargado = new List<Collider>();

    float proximoReplan;
    float ultimaFrase = -10f;
    float proximoGolpe;
    float tiempoSinLlegar;
    float esfuerzo;
    float progresoCuracion;
    float ultimaCuracion = -100f;

    public bool Sabe(Habilidad h) => identidad != null && identidad.Tiene(h);
    public string Habilidades => identidad != null ? identidad.TextoHabilidades() : "";
    bool LlevaTubo => inventario != null && inventario.TieneTubo;
    bool LlevaExtintor => inventario != null && inventario.TieneExtintor && inventario.LitrosExtintor > 0.05f;

    // ─────────────────────────────── Reclutar / liberar ───────────────────────────────

    public static AyudanteNPC Reclutar(NPCBase npc, Transform jugador)
    {
        if (npc == null || !npc.EstaVivo || npc.NecesitaAyuda || npc.EstadoActual == EstadoNPC.ASalvo)
        {
            return null;
        }
        AyudanteNPC a = npc.GetComponent<AyudanteNPC>();
        if (a == null)
        {
            if (Grupo.Count >= MaximoGrupo) return null;
            a = npc.gameObject.AddComponent<AyudanteNPC>();
        }
        a.jugador = jugador;
        a.Decir(Frase("¡Voy contigo!", "¡Vamos, te sigo!", "¡Dime qué hago!", "¡Ok, juntos!"));
        return a;
    }

    void Awake()
    {
        npc = GetComponent<NPCBase>();
        identidad = GetComponent<IdentidadPersona>();
        inventario = GetComponent<InventarioPersona>();
        motor = npc.Motor;
        npc.BajoOrdenes = true;
        cuerpoVisual = transform.childCount > 0 ? transform.GetChild(0) : null;
        if (cuerpoVisual != null) rotCuerpoOriginal = cuerpoVisual.localRotation;
        if (!Grupo.Contains(this)) Grupo.Add(this);
    }

    void OnDestroy()
    {
        Grupo.Remove(this);
        if (npc != null) npc.BajoOrdenes = false;
        if (cuerpoVisual != null) cuerpoVisual.localRotation = rotCuerpoOriginal;
    }

    /// <summary>Deja el grupo. Si ya hay emergencia, evacua por su cuenta (sin guía).</summary>
    public void Liberar(bool evacuar)
    {
        SoltarCargado(Vector3.zero);
        if (Orden == OrdenAyudante.Escoltar && herido != null && herido.EstaVivo && jugador != null)
        {
            herido.CambiarGuia(jugador);
        }
        npc.BajoOrdenes = false;
        bool emergencia = GestorEmergencia.Instancia != null && GestorEmergencia.Instancia.EmergenciaIniciada;
        if (evacuar || emergencia)
        {
            npc.EvacuarPorSuCuenta(true);
        }
        Destroy(this);
    }

    // ─────────────────────────────── Órdenes ───────────────────────────────

    void Cambiar(OrdenAyudante orden)
    {
        Orden = orden;
        tiempoSinLlegar = 0f;
        proximoReplan = 0f;
        esfuerzo = 0f;
        if (cuerpoVisual != null) cuerpoVisual.localRotation = rotCuerpoOriginal;
    }

    public void OrdenSeguir()
    {
        Cambiar(OrdenAyudante.Seguir);
        Decir(Frase("¡Te sigo!", "¡Detrás de ti!", "¡Vamos!"));
    }

    public void OrdenEsperar()
    {
        Cambiar(OrdenAyudante.Esperar);
        motor.Detener();
        Decir(Frase("Espero aquí.", "Ok, me quedo.", "Aquí estaré."));
    }

    public void OrdenIrA(Vector3 punto)
    {
        Cambiar(OrdenAyudante.IrA);
        puntoDestino = punto;
        Decir(Frase("¡Voy!", "¡Entendido!", "¡Allá voy!"));
    }

    public void OrdenForzarPuerta(PuertaAtascada p)
    {
        Cambiar(OrdenAyudante.ForzarPuerta);
        puerta = p;
        colliderObjetivo = p.GetComponentInChildren<Collider>();
        Decir(Frase("¡A empujar esa puerta!", "¡Entre todos la abrimos!", "¡Voy a la puerta!"));
    }

    public void OrdenGolpear(IDanable d, Collider c)
    {
        Cambiar(OrdenAyudante.Golpear);
        objetivoGolpe = d;
        colliderObjetivo = c;
        Decir(Cargando ? Frase("¡Le tiro esto!", "¡Cuidado, lo lanzo!") : Frase("¡Lo derribo!", "¡Voy a romper eso!", "¡Déjamelo a mí!"));
    }

    public void OrdenRecoger(ObjetoLanzable o)
    {
        Cambiar(OrdenAyudante.Recoger);
        objeto = o;
        Decir(Frase("¡Lo agarro!", "¡Voy por eso!"));
    }

    public void OrdenApagar(Fuego f)
    {
        if (!f.PuedeApagarse)
        {
            Decir("¡Ese fuego es enorme, nos vamos a quemar!");
            return;
        }
        Cambiar(OrdenAyudante.Apagar);
        fuego = f;
        Decir(Frase("¡Lo sofoco con mi chaqueta!", "¡Voy a apagarlo!"));
    }

    public void OrdenCurarJugador()
    {
        if (Time.time - ultimaCuracion < 25f)
        {
            Decir("¡No me quedan vendas todavía, espera un poco!");
            return;
        }
        Cambiar(OrdenAyudante.Curar);
        progresoCuracion = 0f;
        Decir(Frase("¡Quédate quieto, te curo!", "¡Déjame ver esa herida!"));
    }

    public void OrdenRescatar(NPCBase persona)
    {
        Cambiar(OrdenAyudante.Rescatar);
        herido = persona;
        Decir(Frase($"¡Yo me encargo de {persona.NombreVisible}!", "¡Voy a ayudarle!", "¡Lo saco yo!"));
    }

    // ─────────────────────────────── Bucle ───────────────────────────────

    void Update()
    {
        if (npc == null || !npc.EstaVivo)
        {
            Morir();
            return;
        }
        if (npc.EstadoActual == EstadoNPC.ASalvo)
        {
            Destroy(this);
            return;
        }

        // Llegó al patio con el jugador: queda a salvo.
        bool emergencia = GestorEmergencia.Instancia != null && GestorEmergencia.Instancia.EmergenciaIniciada;
        Transform patio = npc.PuntoEncuentro;
        if (emergencia && patio != null && Vector3.Distance(transform.position, patio.position) <= 4f)
        {
            SoltarCargado(Vector3.zero);
            npc.BajoOrdenes = false;
            npc.MarcarASalvo();
            Destroy(this);
            return;
        }

        switch (Orden)
        {
            case OrdenAyudante.Seguir: ActualizarSeguir(); break;
            case OrdenAyudante.Esperar: break;
            case OrdenAyudante.IrA:
                if (Acercar(puntoDestino, 1.2f)) Cambiar(OrdenAyudante.Esperar);
                break;
            case OrdenAyudante.ForzarPuerta: ActualizarForzarPuerta(); break;
            case OrdenAyudante.Golpear: ActualizarGolpear(); break;
            case OrdenAyudante.Recoger: ActualizarRecoger(); break;
            case OrdenAyudante.Apagar: ActualizarApagar(); break;
            case OrdenAyudante.Rescatar: ActualizarRescatar(); break;
            case OrdenAyudante.Escoltar: ActualizarEscoltar(); break;
            case OrdenAyudante.Curar: ActualizarCurar(); break;
        }

        AnimarEsfuerzo();
    }

    void ActualizarSeguir()
    {
        if (jugador == null) return;
        float d = Vector3.Distance(transform.position, jugador.position);
        if (d > 2.6f && Time.time >= proximoReplan)
        {
            proximoReplan = Time.time + 0.35f;
            motor.EstablecerIntencionCorrer(d > 5f);
            motor.IrADestino(jugador.position, 2.0f);
        }
        else if (d <= 2.2f)
        {
            motor.EstablecerIntencionCorrer(false);
        }
    }

    /// <summary>Camina hasta 'destino'. Devuelve true cuando está a menos de 'distancia'.</summary>
    bool Acercar(Vector3 destino, float distancia)
    {
        Vector3 delta = destino - transform.position;
        float vertical = Mathf.Abs(delta.y);
        delta.y = 0f;
        if (delta.magnitude <= distancia && vertical < 2.2f)
        {
            motor.Detener();
            tiempoSinLlegar = 0f;
            return true;
        }

        if (Time.time >= proximoReplan)
        {
            proximoReplan = Time.time + 0.5f;
            Vector3 meta = destino;
            if (NavMesh.SamplePosition(destino, out NavMeshHit hit, 3f, NavMesh.AllAreas))
            {
                meta = hit.position;
            }
            motor.EstablecerIntencionCorrer(delta.magnitude > 6f);
            motor.IrADestino(meta, Mathf.Max(0.3f, distancia * 0.6f));
        }

        tiempoSinLlegar += Time.deltaTime;
        if (tiempoSinLlegar > 14f || (tiempoSinLlegar > 3f && motor.RutaBloqueadaOInvalida && motor.HaLlegadoADestino))
        {
            Decir(Frase("¡No puedo llegar ahí!", "¡Está bloqueado, no paso!"));
            Cambiar(OrdenAyudante.Seguir);
        }
        return false;
    }

    Vector3 PuntoCercano(Collider c)
    {
        if (c == null) return transform.position;
        Vector3 p = c.ClosestPoint(transform.position);
        return new Vector3(p.x, transform.position.y, p.z) + (transform.position - p).normalized * 0.1f;
    }

    void Mirar(Vector3 p)
    {
        Vector3 d = p - transform.position;
        d.y = 0f;
        if (d.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), Time.deltaTime * 8f);
        }
    }

    void ActualizarForzarPuerta()
    {
        if (puerta == null || puerta.AbiertaPorFuerza || puerta.PasoDesbloqueado)
        {
            Decir(Frase("¡Abierta! ¡Pasa!", "¡Listo, cedió!"));
            Cambiar(OrdenAyudante.Seguir);
            return;
        }

        Vector3 frente = colliderObjetivo != null ? colliderObjetivo.ClosestPoint(transform.position) : puerta.transform.position;
        if (Cargando)
        {
            if (Acercar(frente, 5f)) LanzarCargado(frente);
            return;
        }
        if (!Acercar(frente, 1.3f)) return;

        Mirar(frente);
        esfuerzo = 1f;
        PersonaAnimada.De(this)?.Forcejear();

        // Fuerza: cuenta a los compañeros empujando esta misma puerta + el jugador si está pegado a ella.
        // Quien sabe abrir puertas vale por dos (puede hacerlo solo); quien tiene fuerza ayuda más.
        float personas = 0f;
        foreach (AyudanteNPC a in Grupo)
        {
            if (a != null && a.Orden == OrdenAyudante.ForzarPuerta && a.puerta == puerta && a.esfuerzo > 0.5f)
            {
                personas += a.Sabe(Habilidad.AbrirPuertas) ? 2f : a.Sabe(Habilidad.Fuerza) ? 1.5f : 1f;
            }
        }
        if (jugador != null && Vector3.Distance(jugador.position, frente) < 2.4f) personas += 1f;

        if (personas < 2f)
        {
            Decir("¡Sola/o no puedo! ¡Ayúdame a empujar o trae a alguien más!", 6f);
            puerta.AplicarFuerzaGrupal(0f);
            return;
        }

        float fuerza = 24f * (Sabe(Habilidad.AbrirPuertas) ? 1.6f : 1f) * (Sabe(Habilidad.Fuerza) ? 1.25f : 1f);
        if (puerta.AplicarFuerzaGrupal(fuerza * Time.deltaTime))
        {
            Decir("¡Cedió! ¡Vamos!");
            Cambiar(OrdenAyudante.Seguir);
        }
        else
        {
            Decir(Frase("¡Uno, dos… EMPUJEN!", "¡Fuerza, ya casi!", "¡Otra vez!"), 3f);
        }
    }

    void ActualizarGolpear()
    {
        if (objetivoGolpe == null || !objetivoGolpe.EstaVivo || colliderObjetivo == null)
        {
            Decir(Frase("¡Despejado!", "¡Listo, ya no está!"));
            Cambiar(OrdenAyudante.Seguir);
            return;
        }

        Vector3 punto = PuntoCercano(colliderObjetivo);
        if (Cargando)
        {
            if (Acercar(punto, 5f)) LanzarCargado(colliderObjetivo.bounds.center);
            return;
        }
        if (!Acercar(punto, 1.6f)) return;

        Mirar(colliderObjetivo.bounds.center);
        esfuerzo = 1f;
        if (Time.time >= proximoGolpe)
        {
            proximoGolpe = Time.time + Random.Range(0.7f, 1.0f);
            PersonaAnimada.De(this)?.Golpear();
            Vector3 dir = (colliderObjetivo.bounds.center - transform.position).normalized;
            float dano = 16f * (Sabe(Habilidad.Demolicion) ? 2f : 1f) * (LlevaTubo ? (Sabe(Habilidad.Herramientas) ? 2.2f : 1.6f) : 1f);
            objetivoGolpe.RecibirDano(new InfoDano(dano, TipoDano.Contundente, gameObject, false,
                colliderObjetivo.ClosestPoint(transform.position + Vector3.up), dir));
        }
    }

    void ActualizarRecoger()
    {
        if (objeto == null || objeto.EnManos)
        {
            Cambiar(OrdenAyudante.Seguir);
            return;
        }
        Rigidbody rb = objeto.Cuerpo;
        if (rb == null)
        {
            Cambiar(OrdenAyudante.Seguir);
            return;
        }
        if (!Acercar(objeto.transform.position, 1.5f)) return;

        if (rb.mass > (Sabe(Habilidad.Fuerza) ? 160f : 45f))
        {
            Decir("¡Pesa demasiado, no puedo levantarlo!");
            Cambiar(OrdenAyudante.Seguir);
            return;
        }

        cargado = objeto;
        cargado.EnManos = true;
        rb.isKinematic = true;
        collidersCargado.Clear();
        foreach (Collider c in cargado.GetComponentsInChildren<Collider>())
        {
            if (c.enabled)
            {
                c.enabled = false;
                collidersCargado.Add(c);
            }
        }
        cargado.transform.SetParent(transform, true);
        cargado.transform.localPosition = new Vector3(0f, 2.0f, 0.25f);
        Decir(Frase("¡Lo tengo! Dime dónde lo tiro.", "¡Listo! ¿Contra qué lo lanzo?"));
        Cambiar(OrdenAyudante.Seguir);
    }

    void LanzarCargado(Vector3 objetivo)
    {
        if (cargado == null) return;
        Mirar(objetivo);
        ObjetoLanzable o = cargado;
        Vector3 desde = transform.position + Vector3.up * 1.8f + transform.forward * 0.6f;
        SoltarCargado(Vector3.zero);
        o.transform.position = desde;
        Vector3 dir = (objetivo - desde).normalized;
        o.MarcarLanzado();
        if (o.Cuerpo != null)
        {
            o.Cuerpo.linearVelocity = dir * 15f + Vector3.up * 1.5f;
            o.Cuerpo.angularVelocity = Random.insideUnitSphere * 6f;
        }
        Decir(Frase("¡Ahí va!", "¡Toma!"));
    }

    void SoltarCargado(Vector3 velocidad)
    {
        if (cargado == null) return;
        cargado.transform.SetParent(null, true);
        foreach (Collider c in collidersCargado)
        {
            if (c != null) c.enabled = true;
        }
        collidersCargado.Clear();
        if (cargado.Cuerpo != null)
        {
            cargado.Cuerpo.isKinematic = false;
            cargado.Cuerpo.linearVelocity = velocidad;
        }
        cargado.EnManos = false;
        cargado = null;
    }

    void ActualizarApagar()
    {
        if (fuego == null || !fuego.Encendido)
        {
            Decir(Frase("¡Apagado!", "¡Lo controlé!"));
            Cambiar(OrdenAyudante.Seguir);
            return;
        }
        if (!Acercar(fuego.transform.position, 2.0f)) return;
        Mirar(fuego.transform.position);
        esfuerzo = 1f;
        PersonaAnimada.De(this)?.Forcejear();
        // Si lleva extintor lo usa (mucho más efectivo); si no, lo sofoca con la chaqueta.
        InventarioPersona inv = inventario;
        if (LlevaExtintor)
        {
            inv.LitrosExtintor = Mathf.Max(0f, inv.LitrosExtintor - 0.55f * Time.deltaTime);
            float eficacia = Sabe(Habilidad.Extincion) || Sabe(Habilidad.Herramientas) ? 1.4f : 1f;
            fuego.RecibirAgenteExtintor(45f * eficacia * Time.deltaTime);
            Decir(Frase("¡Usando el extintor!", "¡Ya casi lo apago!"), 4f);
        }
        else
        {
            fuego.RecibirAgenteExtintor((Sabe(Habilidad.Extincion) ? 18f : 7f) * Time.deltaTime);
            Decir(Frase("¡Quema! ¡Pero ya casi!", "¡Sigo sofocándolo!"), 4f);
        }
    }

    void ActualizarRescatar()
    {
        if (herido == null || !herido.EstaVivo)
        {
            Decir("…Llegamos tarde.");
            Cambiar(OrdenAyudante.Seguir);
            return;
        }
        if (!herido.NecesitaAyuda)
        {
            Cambiar(OrdenAyudante.Seguir);
            return;
        }
        if (!Acercar(herido.transform.position, 1.6f)) return;

        if (herido.AuxiliarPor(transform))
        {
            if (Sabe(Habilidad.PrimerosAuxilios) && herido.Salud != null)
            {
                herido.Salud.Curar(35f);
                Decir("Le hice un torniquete. ¡Ya no sangra tanto!");
            }
            Decir($"¡Tranquilo, te saco de aquí! Lo llevo al patio.");
            Cambiar(OrdenAyudante.Escoltar);
        }
    }

    void ActualizarCurar()
    {
        if (jugador == null)
        {
            Cambiar(OrdenAyudante.Seguir);
            return;
        }
        if (!Acercar(jugador.position, 1.7f))
        {
            progresoCuracion = 0f;
            return;
        }
        Mirar(jugador.position);
        esfuerzo = 0.7f;
        PersonaAnimada.De(this)?.Forcejear();
        progresoCuracion += Time.deltaTime;
        if (progresoCuracion >= 2.5f)
        {
            SaludJugador s = jugador.GetComponent<SaludJugador>();
            if (s != null && s.EstaVivo) s.Curar(45f);
            ultimaCuracion = Time.time;
            Decir("¡Listo, vendado! Sigamos.");
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion("Te curaron (+45 de vida).", TipoIndicacion.MisionCumplida, 2.5f);
            Cambiar(OrdenAyudante.Seguir);
        }
    }

    void ActualizarEscoltar()
    {
        if (herido == null || !herido.EstaVivo || herido.EstadoActual == EstadoNPC.ASalvo)
        {
            // Ya lo dejó a salvo (o murió): sigue evacuando él/ella mismo/a.
            npc.EvacuarPorSuCuenta(true);
            Destroy(this);
            return;
        }

        // Espera al herido si se quedó atrás.
        float d = Vector3.Distance(transform.position, herido.transform.position);
        if (d > 5f)
        {
            motor.Detener();
            return;
        }
        if (Time.time >= proximoReplan)
        {
            proximoReplan = Time.time + 1.2f;
            npc.IrAlPuntoEncuentro(false);
        }
    }

    void AnimarEsfuerzo()
    {
        esfuerzo = Mathf.MoveTowards(esfuerzo, 0f, Time.deltaTime * 0.8f);
        if (cuerpoVisual == null) return;
        if (esfuerzo > 0.05f)
        {
            float vaiven = Mathf.Sin(Time.time * 11f) * 10f * esfuerzo;
            cuerpoVisual.localRotation = rotCuerpoOriginal * Quaternion.Euler(12f * esfuerzo + vaiven, 0f, 0f);
        }
        else
        {
            cuerpoVisual.localRotation = Quaternion.Slerp(cuerpoVisual.localRotation, rotCuerpoOriginal, Time.deltaTime * 6f);
        }
    }

    void Morir()
    {
        SoltarCargado(Vector3.zero);
        if (herido != null && herido.EstaVivo && jugador != null)
        {
            herido.CambiarGuia(jugador);
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                $"{herido.NombreVisible} se quedó sin quien lo guíe. ¡Ahora te sigue a ti!",
                TipoIndicacion.Advertencia, 4f);
        }
        Destroy(this);
    }

    // ─────────────────────────────── Texto ───────────────────────────────

    public string DescripcionEstado()
    {
        string extra = Cargando ? " (carga objeto)" : "";
        switch (Orden)
        {
            case OrdenAyudante.Seguir: return "te sigue" + extra;
            case OrdenAyudante.Esperar: return "espera" + extra;
            case OrdenAyudante.IrA: return "va al punto" + extra;
            case OrdenAyudante.ForzarPuerta: return esfuerzo > 0.5f ? "empuja la puerta" : "va a la puerta";
            case OrdenAyudante.Golpear: return Cargando ? "va a lanzar" : (esfuerzo > 0.5f ? "golpea" : "va a derribar");
            case OrdenAyudante.Recoger: return "va a recoger";
            case OrdenAyudante.Apagar: return esfuerzo > 0.5f ? "sofoca el fuego" : "va al fuego";
            case OrdenAyudante.Rescatar: return "va por el herido";
            case OrdenAyudante.Escoltar: return "lleva un herido al patio";
            case OrdenAyudante.Curar: return "te está curando";
        }
        return "";
    }

    public void Decir(string frase, float cooldown = 1.5f)
    {
        if (Time.time - ultimaFrase < cooldown) return;
        ultimaFrase = Time.time;
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion($"{npc.NombreVisible}: «{frase}»", TipoIndicacion.Informativa, 2.6f);
    }

    static string Frase(params string[] opciones)
    {
        return opciones[Random.Range(0, opciones.Length)];
    }
}
