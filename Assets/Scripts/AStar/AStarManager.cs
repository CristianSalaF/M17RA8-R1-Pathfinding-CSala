using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class AStarManager : MonoBehaviour, InputSystem_Actions.IPlayerActions
{
    public static AStarManager Instance;

    [Header("Tokens")]
    public GameObject openToken;
    public GameObject closedToken;
    public GameObject pathToken;
    public GameObject startToken;
    public GameObject endToken;

    [Header("Step delay (0 = wait for click)")]
    public float autoStepDelay = 0f; // 0= automàtic, temps en segons = automàtic.

    [Header("UI")]
    [SerializeField] private TMPro.TextMeshProUGUI logText;

    private List<Way>  _openList   = new();
    private List<Node> _closedList = new();

    private Dictionary<Node, GameObject> _openTokens   = new();
    private Dictionary<Node, GameObject> _closedTokens = new();

    private int _stepCount = 0;

    // Cost acumulat per node (node → cost-g)
    private Dictionary<Node, float> _gCost = new();

    private bool _waitingForClick = false;
    private InputSystem_Actions _input;
    
    private Node[,]  _nodeMatrix;
    private int      _size;
    private int      _startX, _startY, _endX, _endY;

    void Awake()
    {
        Instance = this;
        _input   = new InputSystem_Actions();
        _input.Player.SetCallbacks(this);
    }

    void OnEnable()  => _input.Player.Enable();
    void OnDisable() => _input.Player.Disable();
    
    public void StartAStar(Node[,] nodeMatrix, int size,
                           int startX, int startY,
                           int endX,   int endY)
    {
        _nodeMatrix = nodeMatrix;
        _size       = size;
        _startX     = startX;  _startY = startY;
        _endX       = endX;    _endY   = endY;

        logText.text = "Log:";

        // Marcadors visuals d'inici i final
        Instantiate(startToken, Calculs.CalculatePoint(startX, startY), Quaternion.identity);
        Instantiate(endToken,   Calculs.CalculatePoint(endX,   endY),   Quaternion.identity);

        StartCoroutine(RunAStar());
    }
    public void OnNext(InputAction.CallbackContext ctx)
    {
        if (ctx.performed) _waitingForClick = false;
    }

    private IEnumerator RunAStar()
    {
        Node startNode = _nodeMatrix[_startX, _startY];
        Node endNode   = _nodeMatrix[_endX,   _endY];

        _gCost[startNode] = 0f;

        // Inicialitza la llista oberta amb tots els següents nodes des del inici.
        foreach (Way w in startNode.WayList)
        {
            w.ACUMulatedCost      = w.Cost;
            w.NodeDestiny.NodeParent = startNode;
            _gCost[w.NodeDestiny]    = w.ACUMulatedCost;
            AddToOpen(w);
        }

        _closedList.Add(startNode);
        SpawnClosedToken(startNode);

        while (_openList.Count > 0)
        {
            yield return WaitForStep();

            // Cerca el pas més òptim (el més baix: f = g + h)
            Way best = GetBestWay();
            Node current = best.NodeDestiny;

            // Mou d'obert a tancat
            RemoveFromOpen(current);
            _closedList.Add(current);
            SpawnClosedToken(current);

            Log($"Visiting ({current.PositionX},{current.PositionY}) " +
                $"g={best.ACUMulatedCost:F2} h={current.Heuristic:F2} " +
                $"f={best.ACUMulatedCost + current.Heuristic:F2}");

            // Ha trobat la ruta?
            if (current == endNode)
            {
                yield return WaitForStep();
                yield return StartCoroutine(ShowPath(endNode));
                yield break;
            }

            // Cerca veïns
            foreach (Way neighbourWay in current.WayList)
            {
                Node neighbour = neighbourWay.NodeDestiny;

                if (IsInClosed(neighbour)) continue;

                float newG = best.ACUMulatedCost + neighbourWay.Cost;

                if (IsInOpen(neighbour))
                {
                    // ruta més barata trobada
                    if (newG < _gCost[neighbour])
                    {
                        _gCost[neighbour]            = newG;
                        neighbour.NodeParent          = current;
                        GetOpenWay(neighbour).ACUMulatedCost = newG;
                    }
                }
                else
                {
                    Way newWay = new Way(neighbour, neighbourWay.Cost)
                    {
                        ACUMulatedCost = newG
                    };
                    neighbour.NodeParent = current;
                    _gCost[neighbour]    = newG;
                    AddToOpen(newWay);
                }
            }
        }

        Debug.LogWarning("[A*] No path found!");
    }

    private IEnumerator ShowPath(Node endNode)
    {
        var path = new List<Node>();
        Node cur = endNode;

        while (cur != null)
        {
            path.Add(cur);
            cur = cur.NodeParent;
        }
        path.Reverse();

        Log($"Path found — {path.Count} nodes.");

        foreach (Node n in path)
        {
            // Elimina els tokens tancats i els canvia per el camí
            if (_closedTokens.TryGetValue(n, out var old)) Destroy(old);
            Instantiate(pathToken, n.RealPosition, Quaternion.identity);
            Log($"Path node ({n.PositionX},{n.PositionY})");
            yield return WaitForStep();
        }
    }

    private void AddToOpen(Way w)
    {
        _openList.Add(w);
        // token inicial
        Node n = w.NodeDestiny;
        if (_openTokens.TryGetValue(n, out var old)) Destroy(old);
        _openTokens[n] = Instantiate(openToken, n.RealPosition, Quaternion.identity);
    }

    private void RemoveFromOpen(Node n)
    {
        _openList.RemoveAll(w => w.NodeDestiny == n);
        if (_openTokens.TryGetValue(n, out var go)) { Destroy(go); _openTokens.Remove(n); }
    }

    private bool IsInOpen(Node n) =>
        _openList.Exists(w => w.NodeDestiny == n);

    private Way GetOpenWay(Node n) =>
        _openList.Find(w => w.NodeDestiny == n);

    private bool IsInClosed(Node n) => _closedList.Contains(n);

    private Way GetBestWay()
    {
        Way best = _openList[0];
        float bestF = best.ACUMulatedCost + best.NodeDestiny.Heuristic;

        for (int i = 1; i < _openList.Count; i++)
        {
            float f = _openList[i].ACUMulatedCost + _openList[i].NodeDestiny.Heuristic;
            if (f < bestF) { bestF = f; best = _openList[i]; }
        }
        return best;
    }

    private void SpawnClosedToken(Node n)
    {
        if (_closedTokens.TryGetValue(n, out var old)) Destroy(old);
        _closedTokens[n] = Instantiate(closedToken, n.RealPosition, Quaternion.identity);
    }

    private void Log(string msg)
    {
        _stepCount++;
        string line = $"step{_stepCount}: {msg}";
        logText.text += $"\n{line}";
    }
    
    private IEnumerator WaitForStep()
    {
        if (autoStepDelay > 0f)
        {
            yield return new WaitForSeconds(autoStepDelay);
        }
        else
        {
            _waitingForClick = true;
            yield return new WaitUntil(() => !_waitingForClick);
        }
    }
}