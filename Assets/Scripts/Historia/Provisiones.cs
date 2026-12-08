using System.Collections.Generic;
using UnityEngine;

public enum TipoProvision { Comida, Botiquin }

/// <summary>
/// Comida, agua o un botiquín tirados en el edificio. [E] para guardarlo (si te cabe: sin mochila
/// solo llevas 3 cosas chicas, con mochila 8). Es un objeto físico: cae si mueves el pupitre donde está.
/// </summary>
public class ObjetoProvision : MonoBehaviour, IInteractuable
{
    public TipoProvision Tipo;
    public string Nombre = "comida";

    public string ObtenerTextoIndicacion(InteractorJugador interactor)
    {
        InventarioPersona inv = interactor != null ? interactor.GetComponent<InventarioPersona>() : null;
        if (inv != null && inv.Libre <= 0)
        {
            return $"{Nombre}: no te cabe ({inv.Ocupado}/{inv.Capacidad}){(inv.TieneMochila ? "" : " — consigue una mochila")}";
        }
        return $"[E] Guardar {Nombre}";
    }

    public bool PuedeInteractuar(InteractorJugador interactor)
    {
        InventarioPersona inv = interactor != null ? interactor.GetComponent<InventarioPersona>() : null;
        return inv == null || inv.Libre > 0;
    }

    public void Interactuar(InteractorJugador interactor)
    {
        InventarioPersona inv = interactor.GetComponent<InventarioPersona>();
        if (inv == null) inv = interactor.gameObject.AddComponent<InventarioPersona>();
        if (!inv.Guardar(Tipo)) return;
        string tecla = Tipo == TipoProvision.Botiquin ? "[3]/[H]" : "[4]/[J]";
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            $"Guardaste {Nombre} ({inv.Ocupado}/{inv.Capacidad}). Úsalo con {tecla}.", TipoIndicacion.Informativa, 2.5f);
        Destroy(gameObject);
    }
}

/// <summary>Reparte comida y botiquines en el edificio (sobre pupitres y mesas, y si no hay, en el piso).</summary>
public static class ProvisionesFICCT
{
    struct Modelo
    {
        public string Nombre;
        public PrimitiveType Forma;
        public Vector3 Escala;
        public Color Color;
        public Modelo(string n, PrimitiveType f, Vector3 e, Color c) { Nombre = n; Forma = f; Escala = e; Color = c; }
    }

    static readonly Modelo[] comidas =
    {
        new Modelo("una botella de agua", PrimitiveType.Cylinder, new Vector3(0.07f, 0.11f, 0.07f), new Color(0.55f, 0.8f, 1f)),
        new Modelo("un sándwich", PrimitiveType.Cube, new Vector3(0.14f, 0.05f, 0.12f), new Color(0.9f, 0.78f, 0.5f)),
        new Modelo("una barra de cereal", PrimitiveType.Cube, new Vector3(0.12f, 0.025f, 0.04f), new Color(0.75f, 0.45f, 0.2f)),
        new Modelo("una manzana", PrimitiveType.Sphere, new Vector3(0.08f, 0.08f, 0.08f), new Color(0.8f, 0.12f, 0.1f)),
        new Modelo("unas galletas", PrimitiveType.Cylinder, new Vector3(0.09f, 0.03f, 0.09f), new Color(0.85f, 0.65f, 0.35f)),
        new Modelo("un jugo", PrimitiveType.Cube, new Vector3(0.06f, 0.1f, 0.04f), new Color(1f, 0.6f, 0.1f)),
    };

    /// <summary>Coloca provisiones sobre muebles al azar. Devuelve cuántas puso.</summary>
    public static int Colocar(Transform contenedor, int comidaPorPiso = 5, int botiquinesPorPiso = 1)
    {
        List<MuebleFisico> muebles = new List<MuebleFisico>(Object.FindObjectsByType<MuebleFisico>(FindObjectsSortMode.None));
        Dictionary<int, List<MuebleFisico>> porPiso = new Dictionary<int, List<MuebleFisico>>();
        foreach (MuebleFisico m in muebles)
        {
            if (m.Tipo != TipoMueble.Pupitre && m.Tipo != TipoMueble.Mesa) continue;
            int piso = CoordenadasFICCT.Listo ? CoordenadasFICCT.PisoDeAltura(m.transform.position.y) : Mathf.RoundToInt(m.transform.position.y / 3f);
            if (!porPiso.TryGetValue(piso, out List<MuebleFisico> l)) porPiso[piso] = l = new List<MuebleFisico>();
            l.Add(m);
        }

        int puestos = 0;
        foreach (KeyValuePair<int, List<MuebleFisico>> par in porPiso)
        {
            List<MuebleFisico> l = par.Value;
            for (int i = 0; i < comidaPorPiso + botiquinesPorPiso && l.Count > 0; i++)
            {
                MuebleFisico m = l[Random.Range(0, l.Count)];
                l.Remove(m);
                Bounds b = m.LimitesMundo;
                Vector3 sobre = new Vector3(
                    Random.Range(b.min.x + b.extents.x * 0.4f, b.max.x - b.extents.x * 0.4f),
                    b.max.y + 0.08f,
                    Random.Range(b.min.z + b.extents.z * 0.4f, b.max.z - b.extents.z * 0.4f));
                bool botiquin = i >= comidaPorPiso;
                Crear(sobre, botiquin, contenedor);
                puestos++;
            }
        }
        return puestos;
    }

    public static ObjetoProvision Crear(Vector3 pos, bool botiquin, Transform contenedor)
    {
        Modelo md = botiquin
            ? new Modelo("un botiquín", PrimitiveType.Cube, new Vector3(0.22f, 0.12f, 0.16f), new Color(0.95f, 0.95f, 0.95f))
            : comidas[Random.Range(0, comidas.Length)];

        GameObject go = GameObject.CreatePrimitive(md.Forma);
        go.name = botiquin ? "Provision_Botiquin" : "Provision_Comida";
        if (contenedor != null) go.transform.SetParent(contenedor, true);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        go.transform.localScale = md.Escala;
        ObjetoLanzable.Pintar(go, md.Color);

        if (botiquin)
        {
            // Cruz roja encima
            for (int i = 0; i < 2; i++)
            {
                GameObject cruz = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.Destroy(cruz.GetComponent<Collider>());
                cruz.transform.SetParent(go.transform, false);
                cruz.transform.localPosition = new Vector3(0f, 0.51f, 0f);
                cruz.transform.localScale = i == 0 ? new Vector3(0.5f, 0.05f, 0.15f) : new Vector3(0.15f, 0.05f, 0.6f);
                ObjetoLanzable.Pintar(cruz, new Color(0.85f, 0.1f, 0.1f));
            }
        }

        Rigidbody rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.4f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        ObjetoProvision p = go.AddComponent<ObjetoProvision>();
        p.Tipo = botiquin ? TipoProvision.Botiquin : TipoProvision.Comida;
        p.Nombre = md.Nombre;
        return p;
    }
}
