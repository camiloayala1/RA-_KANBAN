using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Evita que los Post-Its se desborden fuera de las columnas del tablero AR Kanban:
/// 1) De 1 a 3 notas: altura completa confortable (120 px).
/// 2) De 4 a 5 notas: compactación automática armónica (hasta 76 px) ajustando colisionadores 3D para que todas quepan sin salirse.
/// 3) De 6 notas en adelante: activa paginación espacial integrada con barra inferior (◀ Pág X/Y • N notas ▶)
///    con botones interactivos tanto por toque UI como por Raycast físico AR, manteniendo 0 desbordamientos.
/// </summary>
public class KanbanColumnLayoutController : MonoBehaviour
{
    [Header("Capacidad de Columna (560px alto total)")]
    public float availableHeight = 455f;
    public float maxCardHeight = 120f;
    public float minCompactCardHeight = 76f;
    public int maxCardsPerPage = 5;

    private VerticalLayoutGroup vlg;
    private RectTransform columnRt;

    // Barra de paginación inferior (creada dinámicamente cuando hay > 5 notas)
    private GameObject pagerBarGo;
    private TMP_Text pagerLabel;
    private Button btnPrev;
    private Button btnNext;

    private int currentPage = 0;
    private int lastKnownChildHash = -1;

    private readonly List<RectTransform> postItCards = new List<RectTransform>();

    void Awake()
    {
        columnRt = GetComponent<RectTransform>();
        vlg = GetComponent<VerticalLayoutGroup>();

        // Asegurar recorte limpio dentro de los bordes de la columna
        if (GetComponent<RectMask2D>() == null)
        {
            gameObject.AddComponent<RectMask2D>();
        }
    }

    void Start()
    {
        RefreshColumnLayout(false);
    }

    void OnTransformChildrenChanged()
    {
        RefreshColumnLayout(false);
    }

    void LateUpdate()
    {
        int hash = transform.childCount;
        if (hash != lastKnownChildHash)
        {
            RefreshColumnLayout(false);
        }
    }

    /// <summary>
    /// Navega a la última página (útil al agregar una nota nueva en esta columna).
    /// </summary>
    public void GoToLastPage()
    {
        CollectCards();
        int totalPages = Mathf.Max(1, Mathf.CeilToInt(postItCards.Count / (float)maxCardsPerPage));
        currentPage = totalPages - 1;
        RefreshColumnLayout(false);
    }

    public void NextPage()
    {
        CollectCards();
        int totalPages = Mathf.Max(1, Mathf.CeilToInt(postItCards.Count / (float)maxCardsPerPage));
        if (currentPage < totalPages - 1)
        {
            currentPage++;
            RefreshColumnLayout(false);
        }
    }

    public void PrevPage()
    {
        if (currentPage > 0)
        {
            currentPage--;
            RefreshColumnLayout(false);
        }
    }

    private void CollectCards()
    {
        postItCards.Clear();
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform ch = transform.GetChild(i);
            if (ch == null) continue;
            if (ch.GetComponent<PostItItem>() != null || ch.name.StartsWith("PostIt"))
            {
                RectTransform rt = ch.GetComponent<RectTransform>();
                if (rt != null) postItCards.Add(rt);
            }
        }
    }

    public void RefreshColumnLayout(bool jumpToEnd)
    {
        if (vlg == null) vlg = GetComponent<VerticalLayoutGroup>();
        CollectCards();
        lastKnownChildHash = transform.childCount;

        int totalCards = postItCards.Count;
        bool needsPagination = totalCards > maxCardsPerPage;
        int totalPages = needsPagination ? Mathf.CeilToInt(totalCards / (float)maxCardsPerPage) : 1;

        if (jumpToEnd)
            currentPage = totalPages - 1;

        currentPage = Mathf.Clamp(currentPage, 0, totalPages - 1);

        int startIdx = needsPagination ? currentPage * maxCardsPerPage : 0;
        int endIdx = needsPagination ? Mathf.Min(startIdx + maxCardsPerPage, totalCards) : totalCards;
        int visibleCount = Mathf.Max(0, endIdx - startIdx);

        // Reservar 44px en la parte inferior cuando la barra de paginación está visible
        float usableH = needsPagination ? (availableHeight - 46f) : availableHeight;
        float spacing = visibleCount <= 3 ? 14f : 8f;

        if (vlg != null)
        {
            vlg.padding = new RectOffset(18, 18, 74, needsPagination ? 54 : 16);
            vlg.spacing = spacing;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
        }

        float targetCardH = maxCardHeight;
        if (visibleCount > 0)
        {
            float maxFittingH = (usableH - spacing * Mathf.Max(0, visibleCount - 1)) / visibleCount;
            targetCardH = Mathf.Clamp(maxFittingH, needsPagination ? 70f : minCompactCardHeight, maxCardHeight);
        }

        for (int i = 0; i < totalCards; i++)
        {
            RectTransform cardRt = postItCards[i];
            bool shouldShow = (i >= startIdx && i < endIdx);

            if (cardRt.gameObject.activeSelf != shouldShow)
                cardRt.gameObject.SetActive(shouldShow);

            if (shouldShow)
            {
                LayoutElement le = cardRt.GetComponent<LayoutElement>();
                if (le == null) le = cardRt.gameObject.AddComponent<LayoutElement>();
                le.minHeight = targetCardH;
                le.preferredHeight = targetCardH;
                le.flexibleHeight = 0f;

                cardRt.sizeDelta = new Vector2(cardRt.sizeDelta.x, targetCardH);

                // Sincronizar BoxCollider 3D con la nueva altura compacta para que el arrastre AR sea milimétrico
                BoxCollider bc = cardRt.GetComponent<BoxCollider>();
                if (bc != null)
                {
                    float colW = cardRt.rect.width > 10f ? cardRt.rect.width : 270f;
                    bc.size = new Vector3(colW, targetCardH, 20f);
                    bc.center = Vector3.zero;
                }

                TMP_Text tmp = cardRt.GetComponentInChildren<TMP_Text>();
                if (tmp != null)
                {
                    tmp.enableAutoSizing = true;
                    tmp.fontSizeMin = 16f;
                    tmp.fontSizeMax = targetCardH < 92f ? 28f : 36f;
                }
            }
        }

        UpdatePagerBar(needsPagination, currentPage + 1, totalPages, totalCards);

        if (columnRt != null)
            LayoutRebuilder.ForceRebuildLayoutImmediate(columnRt);
    }

    private void UpdatePagerBar(bool show, int pageOneBased, int totalPages, int totalCards)
    {
        if (!show)
        {
            if (pagerBarGo != null && pagerBarGo.activeSelf)
                pagerBarGo.SetActive(false);
            return;
        }

        EnsurePagerBarCreated();
        pagerBarGo.SetActive(true);
        pagerBarGo.transform.SetAsLastSibling();

        if (pagerLabel != null)
            pagerLabel.text = $"<b>{pageOneBased}/{totalPages}</b> <color=#94A3B8>({totalCards})</color>";

        if (btnPrev != null)
            btnPrev.interactable = pageOneBased > 1;

        if (btnNext != null)
            btnNext.interactable = pageOneBased < totalPages;
    }

    private void EnsurePagerBarCreated()
    {
        if (pagerBarGo != null) return;

        pagerBarGo = new GameObject("Pager_Bar", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        pagerBarGo.transform.SetParent(transform, false);
        pagerBarGo.layer = gameObject.layer;

        LayoutElement le = pagerBarGo.GetComponent<LayoutElement>();
        le.ignoreLayout = true;

        RectTransform barRt = pagerBarGo.GetComponent<RectTransform>();
        barRt.anchorMin = new Vector2(0.06f, 0f);
        barRt.anchorMax = new Vector2(0.94f, 0f);
        barRt.pivot = new Vector2(0.5f, 0f);
        barRt.anchoredPosition = new Vector2(0f, 8f);
        barRt.sizeDelta = new Vector2(0f, 38f);

        Image bg = pagerBarGo.GetComponent<Image>();
        bg.color = new Color(0.04f, 0.08f, 0.14f, 0.92f);

        // Botón Anterior (<) usando caracteres ASCII universales compatibles con LiberationSans SDF
        btnPrev = CreatePagerButton("Btn_PagePrev", pagerBarGo.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(32f, 0f), "<", true);
        btnPrev.onClick.AddListener(PrevPage);

        // Botón Siguiente (>)
        btnNext = CreatePagerButton("Btn_PageNext", pagerBarGo.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-32f, 0f), ">", false);
        btnNext.onClick.AddListener(NextPage);

        // Etiqueta central
        GameObject lblGo = new GameObject("Txt_PageInfo", typeof(RectTransform));
        lblGo.transform.SetParent(pagerBarGo.transform, false);
        RectTransform lRt = lblGo.GetComponent<RectTransform>();
        lRt.anchorMin = new Vector2(0.22f, 0f);
        lRt.anchorMax = new Vector2(0.78f, 1f);
        lRt.offsetMin = Vector2.zero;
        lRt.offsetMax = Vector2.zero;

        pagerLabel = lblGo.AddComponent<TextMeshProUGUI>();
        pagerLabel.fontSize = 18f;
        pagerLabel.color = new Color(0.00f, 0.95f, 1.00f, 1f);
        pagerLabel.alignment = TextAlignmentOptions.Center;
        pagerLabel.raycastTarget = false;
    }

    private Button CreatePagerButton(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, string symbol, bool isPrev)
    {
        GameObject btnGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(BoxCollider));
        btnGo.transform.SetParent(parent, false);
        btnGo.layer = gameObject.layer;

        RectTransform rt = btnGo.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = new Vector2(48f, 32f);

        Image img = btnGo.GetComponent<Image>();
        img.color = new Color(0.08f, 0.22f, 0.36f, 0.95f);

        BoxCollider bc = btnGo.GetComponent<BoxCollider>();
        bc.size = new Vector3(52f, 36f, 24f);
        bc.center = new Vector3(0f, 0f, -6f);

        KanbanPagerButtonHit hitProxy = btnGo.AddComponent<KanbanPagerButtonHit>();
        hitProxy.columnController = this;
        hitProxy.isNext = !isPrev;

        GameObject txtGo = new GameObject("Text", typeof(RectTransform));
        txtGo.transform.SetParent(btnGo.transform, false);
        RectTransform tRt = txtGo.GetComponent<RectTransform>();
        tRt.anchorMin = Vector2.zero;
        tRt.anchorMax = Vector2.one;
        tRt.offsetMin = Vector2.zero;
        tRt.offsetMax = Vector2.zero;

        TextMeshProUGUI tmp = txtGo.AddComponent<TextMeshProUGUI>();
        tmp.text = $"<b>{symbol}</b>";
        tmp.fontSize = 19f;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;

        return btnGo.GetComponent<Button>();
    }
}

/// <summary>
/// Permite cambiar de página en una columna Kanban tocando directamente en 3D AR (Physics.Raycast).
/// </summary>
public class KanbanPagerButtonHit : MonoBehaviour
{
    public KanbanColumnLayoutController columnController;
    public bool isNext;

    public void Trigger()
    {
        if (columnController == null) return;
        if (isNext) columnController.NextPage();
        else columnController.PrevPage();
    }
}
