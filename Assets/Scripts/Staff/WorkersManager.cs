using System.Collections.Generic;
using ResortEmpire.Appearance;
using ResortEmpire.Buildings;
using ResortEmpire.Services;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

public class WorkersManagers : MonoBehaviour
{
    [System.Serializable]
    internal sealed class WorkerSnapshot
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public int AssignedService = -1;
        public int TargetService = -1;
        public AppearanceData Appearance;
    }


    public enum ManagerMode { worker, free }

    public Worker chosenWorker;
    public ManagerMode mode;

    /// <summary>
    /// Fired when a worker is assigned or transferred to a building: (worker, previousBuilding, newBuilding).
    /// </summary>
    public event System.Action<Worker, ServiceBuildingBehaviour, ServiceBuildingBehaviour> WorkerAssigned;

    internal System.Func<ServiceBuildingBehaviour, bool> OnBuildingTapped { get; set; }

    private bool isActive = true;

    [SerializeField] private Camera mainCamera;
    [SerializeField] private LayerMask interactableLayer;

    [SerializeField] private Worker WorkerPrefab;

    [SerializeField] private Transform[] WorkerSpawnPoints;

    [Header("UI ELEMENTS")]
    public GameObject UI;

    [Header("Buildings Highlighting")]
    public string shaderPropertyName = "OutlineSize";

    private GameObject[] buildings;
    private GameObject[] workers;

    private readonly List<RaycastResult> _uiRaycastResults = new();
    private readonly Dictionary<ServiceBuildingBehaviour, Bounds> _modelHitBounds = new();

    void Start()
    {
        mode = ManagerMode.free;

        chosenWorker = null;
        if (UI != null)
            UI.SetActive(false);

        workers = GameObject.FindGameObjectsWithTag("Worker");
        buildings = GameObject.FindGameObjectsWithTag("Building");

        List<ServiceBuildingBehaviour> availableBuildings = new();

        foreach (GameObject buildingObject in buildings)
        {
            ServiceBuildingBehaviour building = buildingObject != null ? buildingObject.GetComponent<ServiceBuildingBehaviour>() : null;
            if (building != null)
                CacheModelHitBounds(building);

            if (CanAssignWorker(building))
            {
                availableBuildings.Add(building);
            }
        }

        foreach (GameObject workerObject in workers)
        {
            Worker worker = workerObject.GetComponent<Worker>();

            if (worker == null || !worker.isActiveAndEnabled || worker.assignedBuilding != null)
                continue;

            if (availableBuildings.Count == 0)
                break;

            int randomIndex = Random.Range(0, availableBuildings.Count);
            ServiceBuildingBehaviour selectedBuilding = availableBuildings[randomIndex];

            PlaceWorker(selectedBuilding, worker);

            availableBuildings.RemoveAt(randomIndex);

            CancelHighlightBuildings();
        }
    }

    private void CacheModelHitBounds(ServiceBuildingBehaviour building)
    {
        foreach (Collider collider in building.GetComponentsInChildren<Collider>())
        {
            if (collider.enabled && (interactableLayer.value & (1 << collider.gameObject.layer)) != 0)
                return;
        }

        if (building.TryGetModelBounds(out Bounds bounds))
            _modelHitBounds.Add(building, bounds);
    }

    private void Awake()
    {
        if (mainCamera == null)
            mainCamera = Camera.main;

        if (WorkerPrefab == null || WorkerSpawnPoints == null)
            return;

        foreach (Transform point in WorkerSpawnPoints)
        {
            if (point != null)
                Instantiate(WorkerPrefab, point.position, point.rotation, transform.root);
        }
    }

    private void Update()
    {
        if (!isActive) return;

        if (Touchscreen.current != null)
        {
            var touch = Touchscreen.current.primaryTouch;

            if (touch.press.wasPressedThisFrame)
            {
                Vector2 tapPosition = touch.position.ReadValue();
                CastRay(tapPosition);

                return;
            }
        }
        if (Mouse.current != null &&
                 Mouse.current.leftButton.wasPressedThisFrame)
        {
            Vector2 clickPosition = Mouse.current.position.ReadValue();
            CastRay(clickPosition);
        }
    }

    private void CastRay(Vector2 screenPosition)
    {
        if (mainCamera == null || !mainCamera.isActiveAndEnabled || !mainCamera.pixelRect.Contains(screenPosition))
            return;

        if (EventSystem.current != null)
        {
            var pointer = new PointerEventData(EventSystem.current) { position = screenPosition };
            _uiRaycastResults.Clear();
            EventSystem.current.RaycastAll(pointer, _uiRaycastResults);

            foreach (RaycastResult result in _uiRaycastResults)
            {
                if (result.module is UnityEngine.UI.GraphicRaycaster)
                    return;
            }
        }

        Ray ray = mainCamera.ScreenPointToRay(screenPosition);

        if (Physics.Raycast(ray, out RaycastHit hit, 100f, interactableLayer))
        {
            Worker worker = hit.collider.GetComponentInParent<Worker>();
            if (worker != null)
            {
                TryAssignWorker(GetAvailableBuilding(), worker);
                return;
            }

            ServiceBuildingBehaviour building = hit.collider.GetComponentInParent<ServiceBuildingBehaviour>();
            if (building != null)
                TapBuilding(building);

            return;
        }

        ServiceBuildingBehaviour nearest = null;
        float nearestDistance = 100f;
        foreach (var entry in _modelHitBounds)
        {
            if (entry.Key.isActiveAndEnabled && entry.Key.Destination?.IsAvailable == true
                && entry.Value.IntersectRay(ray, out float distance) && distance < nearestDistance)
            {
                nearest = entry.Key;
                nearestDistance = distance;
            }
        }

        if (nearest != null)
            TapBuilding(nearest);
    }

    private void TapBuilding(ServiceBuildingBehaviour building)
    {
        if (OnBuildingTapped?.Invoke(building) != true && building.assignedWorker != null)
            TryAssignWorker(GetAvailableBuilding(), building.assignedWorker);
    }

    public void TryAssignWorker(ServiceBuildingBehaviour building, Worker worker)
    {
        AssignWorker(building, worker);
    }

    public bool TryOpenWithWorker(ServiceBuildingBehaviour building)
    {
        if (building == null || building.Building == null || building.Building.IsUnlocked)
            return false;

        if (!building.isActiveAndEnabled || building.workerPoint == null || WorkerPrefab == null || workers == null)
        {
            Debug.LogError($"Cannot open '{building.name}': assign its worker point and initialize the worker manager.", this);
            return false;
        }

        Transform position = building.workerPoint;
        Worker worker = Instantiate(WorkerPrefab, position.position, position.rotation, transform.root);
        System.Array.Resize(ref workers, workers.Length + 1);
        workers[workers.Length - 1] = worker.gameObject;
        PlaceWorker(building, worker);
        building.Building.Unlock();
        return true;
    }

    private static void PlaceWorker(ServiceBuildingBehaviour building, Worker worker)
    {
        building.HasWorker = true;
        building.assignedWorker = worker;
        worker.assignedBuilding = building;
        worker.transform.SetPositionAndRotation(worker.GetStandingPosition(building), building.workerPoint.rotation);
        building.Building?.SetWorkerAssigned(true);
    }


    internal WorkerSnapshot[] Capture()
    {
        List<WorkerSnapshot> snapshot = new();
        foreach (GameObject workerObject in workers)
        {
            if (workerObject == null || !workerObject.TryGetComponent(out Worker worker))
                continue;

            snapshot.Add(new WorkerSnapshot
            {
                Position = worker.transform.position,
                Rotation = worker.transform.rotation,
                AssignedService = ServiceId(worker.assignedBuilding),
                TargetService = ServiceId(worker.targetBuilding),
                Appearance = worker.GetComponent<NpcAppearance>()?.Capture()
            });
        }

        return snapshot.ToArray();
    }


    internal bool CanRestore(WorkerSnapshot[] snapshot, IReadOnlyDictionary<ServiceType, ServiceBuildingBehaviour> byService)
    {
        if (snapshot == null || workers == null || snapshot.Length < workers.Length
            || snapshot.Length > workers.Length + byService.Count
            || (snapshot.Length > workers.Length && WorkerPrefab == null))
            return false;

        HashSet<int> occupied = new();
        foreach (WorkerSnapshot worker in snapshot)
        {
            if (worker == null || !float.IsFinite(worker.Position.sqrMagnitude)
                || !float.IsFinite(Quaternion.Dot(worker.Rotation, worker.Rotation))
                || (worker.AssignedService >= 0 && worker.TargetService >= 0))
                return false;

            int service = Mathf.Max(worker.AssignedService, worker.TargetService);
            if (service >= 0 && (!byService.ContainsKey((ServiceType)service) || !occupied.Add(service)))
                return false;
        }

        return true;
    }


    internal void Restore(WorkerSnapshot[] snapshot, IReadOnlyDictionary<ServiceType, ServiceBuildingBehaviour> byService)
    {
        foreach (ServiceBuildingBehaviour building in byService.Values)
            building.ResetWorkerAssignment();

        int existing = workers.Length;
        System.Array.Resize(ref workers, snapshot.Length);
        for (int i = 0; i < snapshot.Length; i++)
        {
            WorkerSnapshot state = snapshot[i];
            Worker worker = i < existing ? workers[i].GetComponent<Worker>()
                : Instantiate(WorkerPrefab, state.Position, state.Rotation, transform.root);
            workers[i] = worker.gameObject;
            worker.GetComponent<NpcAppearance>()?.Apply(state.Appearance);
            worker.assignedBuilding = null;
            worker.targetBuilding = null;
            if (state.AssignedService >= 0)
                PlaceWorker(byService[(ServiceType)state.AssignedService], worker);

            worker.transform.SetPositionAndRotation(state.Position, state.Rotation);
            if (state.TargetService >= 0)
                worker.MoveToBuilding(byService[(ServiceType)state.TargetService]);
        }
    }


    private static int ServiceId(ServiceBuildingBehaviour building)
    {
        return building?.Destination != null ? (int)building.Destination.Service : -1;
    }

    public void AssignWorker(ServiceBuildingBehaviour building, Worker worker)
    {
        if (worker == null || !worker.isActiveAndEnabled || !CanAssignWorker(building))
        {
            Debug.Log("Worker or target building is unavailable.");
            CancelWorkerAssignment();

            return;
        }

        ServiceBuildingBehaviour previousBuilding = worker.assignedBuilding != null
            ? worker.assignedBuilding
            : worker.targetBuilding;

        if (worker.assignedBuilding != null)
        {
            worker.assignedBuilding.ResetWorkerAssignment();
            worker.assignedBuilding = null;
        }

        worker.MoveToBuilding(building);

        WorkerAssigned?.Invoke(worker, previousBuilding, building);

        CancelWorkerAssignment();
    }

    public void ChooseWorker(Worker worker)
    {
        if (worker == null || !worker.isActiveAndEnabled)
        {
            CancelWorkerAssignment();

            return;
        }

        chosenWorker = worker;
        mode = ManagerMode.worker;
        HighlightAvailableBuildings(true);
        if (UI != null)
            UI.SetActive(true);
    }

    public void CancelWorkerAssignment()
    {
        chosenWorker = null;
        mode = ManagerMode.free;
        CancelHighlightBuildings();
        if (UI != null)
            UI.SetActive(false);
    }

    internal bool CanAssignWorker(ServiceBuildingBehaviour building)
    {
        if (building == null || !building.isActiveAndEnabled || building.workerPoint == null
            || building.HasWorker || building.assignedWorker != null)
            return false;

        if (workers != null)
        {
            foreach (GameObject workerObject in workers)
            {
                if (workerObject == null) continue;
                Worker w = workerObject.GetComponent<Worker>();
                if (w != null && w.targetBuilding == building)
                    return false;
            }
        }

        ServiceDestination destination = building.GetComponentInParent<ServiceDestination>();

        return destination != null && destination.IsAvailable;
    }

    public ServiceBuildingBehaviour GetAvailableBuilding()
    {
        if (buildings == null)
            return null;

        foreach (GameObject buildingObject in buildings)
        {
            ServiceBuildingBehaviour building = buildingObject != null ? buildingObject.GetComponent<ServiceBuildingBehaviour>() : null;

            if (CanAssignWorker(building))
                return building;
        }

        return null;
    }

    public void HighlightAvailableBuildings(bool highlight)
    {
        if (buildings == null || string.IsNullOrEmpty(shaderPropertyName))
            return;

        foreach (GameObject buildingObject in buildings)
        {
            ServiceBuildingBehaviour building = buildingObject != null ? buildingObject.GetComponent<ServiceBuildingBehaviour>() : null;

            if (!CanAssignWorker(building))
                continue;

            Renderer[] renderers = buildingObject.GetComponentsInChildren<Renderer>();

            foreach (Renderer renderer in renderers)
            {
                foreach (Material material in renderer.materials)
                {
                    bool hasProperty = material.HasProperty(shaderPropertyName);

                    if (hasProperty)
                    {
                        float intensity = highlight ? building.HighlightIntensity : 0f;
                        material.SetFloat(shaderPropertyName, intensity);
                    }
                }
            }
        }
    }

    public void CancelHighlightBuildings()
    {
        if (buildings == null || string.IsNullOrEmpty(shaderPropertyName))
            return;

        foreach (GameObject buildingObject in buildings)
        {
            ServiceBuildingBehaviour building = buildingObject != null ? buildingObject.GetComponent<ServiceBuildingBehaviour>() : null;

            if (building == null)
                continue;

            Renderer[] renderers = buildingObject.GetComponentsInChildren<Renderer>();

            foreach (Renderer renderer in renderers)
            {
                foreach (Material material in renderer.materials)
                {
                    bool hasProperty = material.HasProperty(shaderPropertyName);

                    if (hasProperty)
                    {
                        material.SetFloat(shaderPropertyName, 0f);
                    }
                }
            }
        }
    }
}
