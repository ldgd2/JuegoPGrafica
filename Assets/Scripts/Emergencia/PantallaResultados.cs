using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Requerimiento 3: Pantalla final de resultados del simulacro de incendio en la FICCT.
/// Muestra el tiempo de evacuación, las personas salvadas, las misiones cumplidas y si el simulacro
/// fue un ÉXITO o un FRACASO, permitiendo reiniciar con clic o pulsando [R].
/// Se autogenera en tiempo de ejecución si no se diseñó previamente un Canvas de resultados en la escena.
/// </summary>
public class PantallaResultados : MonoBehaviour
{
    [Header("Referencias UI Opcionales (se autogeneran si faltan)")]
    [SerializeField] GameObject contenedorRaiz;
    [SerializeField] Text textoTituloVeredicto;
    [SerializeField] Text textoSubtituloMotivo;
    [SerializeField] Text textoEstadisticasYMisiones;
    [SerializeField] Button botonReiniciar;

    bool visible;
    bool memorialConstruido;
    Font fuenteBase;

    public static PantallaResultados ObtenerOCrear()
    {
        PantallaResultados existente = FindAnyObjectByType<PantallaResultados>();
        if (existente != null)
        {
            return existente;
        }

        GameObject go = new GameObject("PantallaResultados_Simulacro");
        return go.AddComponent<PantallaResultados>();
    }

    void Awake()
    {
        if (contenedorRaiz != null)
        {
            contenedorRaiz.SetActive(false);
        }

        if (botonReiniciar != null)
        {
            botonReiniciar.onClick.RemoveListener(ReiniciarEscena);
            botonReiniciar.onClick.AddListener(ReiniciarEscena);
        }
    }

    void Update()
    {
        if (!visible)
        {
            return;
        }

        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
        {
            ReiniciarEscena();
        }
    }

    public void MostrarResultados(DatosResultadoSimulacro datos)
    {
        AsegurarUIResultados();
        AsegurarEventSystemParaClick();

        visible = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (contenedorRaiz != null)
        {
            contenedorRaiz.SetActive(true);
        }

        if (textoTituloVeredicto != null)
        {
            textoTituloVeredicto.text = datos.FueExitoso
                ? "SALISTE CON VIDA"
                : "LA EMERGENCIA TERMINÓ";
            textoTituloVeredicto.color = datos.FueExitoso
                ? new Color(0.30f, 0.96f, 0.50f, 1f)
                : new Color(1.00f, 0.72f, 0.35f, 1f);
        }

        if (textoSubtituloMotivo != null)
        {
            textoSubtituloMotivo.text = datos.MotivoResultado;
        }

        if (textoEstadisticasYMisiones != null)
        {
            string tiempoFormateado = GestorSimulacro.Instancia != null
                ? GestorSimulacro.Instancia.FormatearTiempo(datos.TiempoEvacuacionSegundos)
                : $"{datos.TiempoEvacuacionSegundos:0.0} s";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"<b>Tiempo de evacuación:</b>  {tiempoFormateado}");
            sb.AppendLine($"<b>Puntuación total:</b>  <color=#ffd65c>{datos.PuntuacionTotal} pts</color>");
            sb.AppendLine($"   Decano: {datos.DecanosSalvados}×100 · Seguridad: {datos.SeguridadSalvados}×60 · Docentes: {datos.DocentesSalvados}×50 · " +
                          $"Admin: {datos.AdministrativosSalvados}×50 · Téc. Lab: {datos.TecnicosSalvados}×45 · Limpieza: {datos.LimpiezaSalvados}×40 · Alumnos: {datos.AlumnosSalvados}×30");
            sb.AppendLine($"<b>Personas heridas/desorientadas salvadas:</b>  {datos.PersonasEspecialesSalvadas} / {datos.MetaPersonasEspeciales}");
            sb.AppendLine($"<b>Total personas evacuadas al patio:</b>  {datos.TotalPersonasEvacuadas} / {datos.TotalPersonasEdificio}");

            if (datos.BajasTotales > 0)
            {
                sb.AppendLine($"<b>Fallecidos en el accidente:</b>  {datos.BajasTotales}");
            }

            sb.AppendLine($"<b>Misiones cumplidas:</b>  {datos.MisionesCumplidas} / {datos.TotalMisiones}");

            if (datos.DetalleMisiones != null && datos.DetalleMisiones.Count > 0)
            {
                sb.AppendLine("\n<b>Detalle de misiones:</b>");
                for (int i = 0; i < datos.DetalleMisiones.Count; i++)
                {
                    sb.AppendLine(datos.DetalleMisiones[i]);
                }
            }

            textoEstadisticasYMisiones.text = sb.ToString().TrimEnd();
        }

        // Memorial: fila de retratos de las víctimas con nombre y fechas.
        if (!memorialConstruido && contenedorRaiz != null)
        {
            memorialConstruido = true;
            Transform fondo = contenedorRaiz.transform.Find("FondoOscuro");
            RectTransform tarjeta = fondo != null ? fondo.Find("TarjetaResultados") as RectTransform : null;
            if (fondo != null)
            {
                Font f = fuenteBase != null ? fuenteBase : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                MemorialBajas.Construir(fondo, tarjeta, f);
            }
        }
    }

    public void ReiniciarEscena()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void AsegurarEventSystemParaClick()
    {
        if (FindAnyObjectByType<EventSystem>() == null)
        {
            GameObject es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>();
        }
    }

    void AsegurarUIResultados()
    {
        if (contenedorRaiz != null)
        {
            return;
        }

        fuenteBase = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (fuenteBase == null)
        {
            fuenteBase = Resources.GetBuiltinResource<Font>("Arial.ttf");
        }

        GameObject canvasObj = new GameObject("Canvas_Resultados");
        canvasObj.transform.SetParent(transform, false);
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 120;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        canvasObj.AddComponent<GraphicRaycaster>();
        contenedorRaiz = canvasObj;

        // Fondo oscuro traslúcido
        GameObject fondo = new GameObject("FondoOscuro");
        fondo.transform.SetParent(canvasObj.transform, false);
        RectTransform rtFondo = fondo.AddComponent<RectTransform>();
        rtFondo.anchorMin = Vector2.zero;
        rtFondo.anchorMax = Vector2.one;
        rtFondo.sizeDelta = Vector2.zero;
        Image imgFondo = fondo.AddComponent<Image>();
        imgFondo.color = new Color(0.03f, 0.05f, 0.08f, 0.88f);

        // Tarjeta central
        GameObject tarjeta = new GameObject("TarjetaResultados");
        tarjeta.transform.SetParent(fondo.transform, false);
        RectTransform rtTarjeta = tarjeta.AddComponent<RectTransform>();
        rtTarjeta.anchorMin = new Vector2(0.5f, 0.5f);
        rtTarjeta.anchorMax = new Vector2(0.5f, 0.5f);
        rtTarjeta.sizeDelta = new Vector2(820f, 600f);
        Image imgTarjeta = tarjeta.AddComponent<Image>();
        imgTarjeta.color = new Color(0.09f, 0.13f, 0.19f, 0.97f);

        textoTituloVeredicto = CrearTexto("TituloVeredicto", tarjeta.transform,
            new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -55f), new Vector2(-60f, 70f),
            44, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);

        textoSubtituloMotivo = CrearTexto("SubtituloMotivo", tarjeta.transform,
            new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -118f), new Vector2(-80f, 56f),
            22, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.84f, 0.89f, 0.95f, 1f));

        textoEstadisticasYMisiones = CrearTexto("TextoEstadisticas", tarjeta.transform,
            new Vector2(0f, 0.22f), new Vector2(1f, 0.74f),
            Vector2.zero, new Vector2(-100f, 0f),
            22, FontStyle.Normal, TextAnchor.UpperLeft, Color.white);
        textoEstadisticasYMisiones.supportRichText = true;

        // Botón Reiniciar
        GameObject btnObj = new GameObject("BotonReiniciar");
        btnObj.transform.SetParent(tarjeta.transform, false);
        RectTransform rtBtn = btnObj.AddComponent<RectTransform>();
        rtBtn.anchorMin = new Vector2(0.5f, 0f);
        rtBtn.anchorMax = new Vector2(0.5f, 0f);
        rtBtn.anchoredPosition = new Vector2(0f, 65f);
        rtBtn.sizeDelta = new Vector2(360f, 62f);

        Image imgBtn = btnObj.AddComponent<Image>();
        imgBtn.color = new Color(0.16f, 0.52f, 0.86f, 1f);

        botonReiniciar = btnObj.AddComponent<Button>();
        botonReiniciar.targetGraphic = imgBtn;
        botonReiniciar.onClick.AddListener(ReiniciarEscena);

        CrearTexto("TextoBoton", btnObj.transform,
            Vector2.zero, Vector2.one,
            Vector2.zero, Vector2.zero,
            23, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white).text = "REINICIAR SIMULACRO [R]";
    }

    Text CrearTexto(string nombre, Transform padre, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 pos, Vector2 sizeDelta, int fontSize, FontStyle estilo, TextAnchor align, Color color)
    {
        GameObject go = new GameObject(nombre);
        go.transform.SetParent(padre, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.anchoredPosition = pos;
        rt.sizeDelta = sizeDelta;

        Text txt = go.AddComponent<Text>();
        txt.font = fuenteBase;
        txt.fontSize = fontSize;
        txt.fontStyle = estilo;
        txt.alignment = align;
        txt.color = color;
        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        return txt;
    }
}
