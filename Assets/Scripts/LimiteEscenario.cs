using UnityEngine;

// Red de seguridad: si el jugador cae o sale del escenario, vuelve al punto de inicio.
// Los límites se calculan automáticamente a partir del edificio FICCT (4 pisos + patio),
// para que subir escaleras o recorrer el campus no te devuelva al inicio por error.
public class LimiteEscenario : MonoBehaviour
{
    [SerializeField] ControladorPrimeraPersona controlador;
    [SerializeField] Bounds limites = new Bounds(new Vector3(9f, 5f, 3f), new Vector3(30f, 20f, 20f));

    [Header("Ajuste automático")]
    [Tooltip("Calcula los límites con los Renderers del edificio FICCT_Edificio al iniciar.")]
    [SerializeField] bool ajustarAlEdificioAutomaticamente = true;
    [SerializeField] string nombreRaizEdificio = "FICCT_Edificio";
    [SerializeField] Vector3 margenExtra = new Vector3(6f, 8f, 6f);

    Vector3 puntoInicio;

    void Start()
    {
        if (controlador == null)
        {
            controlador = GetComponent<ControladorPrimeraPersona>();
        }

        puntoInicio = transform.position;

        if (ajustarAlEdificioAutomaticamente)
        {
            GameObject edificio = GameObject.Find(nombreRaizEdificio);
            if (edificio != null)
            {
                AjustarA(edificio);
            }
        }
    }

    public void EstablecerPuntoInicio(Vector3 punto)
    {
        puntoInicio = punto;
    }

    /// <summary>Recalcula los límites para que contengan todo el objeto indicado más un margen.</summary>
    public void AjustarA(GameObject raiz)
    {
        Renderer[] renderers = raiz.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            return;
        }

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            b.Encapsulate(renderers[i].bounds);
        }

        b.Encapsulate(puntoInicio);
        b.Expand(margenExtra * 2f);
        limites = b;
    }

    void Update()
    {
        if (controlador != null && !limites.Contains(transform.position))
        {
            controlador.Teletransportar(puntoInicio);
            Debug.Log("El jugador volvió al punto de inicio.");
        }
    }

    // Dibuja los límites en la vista Scene cuando el objeto está seleccionado.
    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.6f);
        Gizmos.DrawWireCube(limites.center, limites.size);
    }
}
