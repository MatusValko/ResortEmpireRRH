using ResortEmpire.Vip;
using UnityEngine;

namespace ResortEmpire.Waves
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-200)]
    public sealed class WaveControllerBehaviour : MonoBehaviour
    {
        [SerializeField] private WaveCatalog Catalog;

        [SerializeField] private VipVisitSettings VipSettings;

#if UNITY_EDITOR
        [Header("Play Mode Testing")]
        [Tooltip("First wave offered when starting Play Mode. Earlier waves are skipped.")]
        [SerializeField, Range(1, WaveCatalog.RequiredWaveCount)] private int StartFromWave = 1;
#endif


        private bool _pausedByApplication;

        private bool _applicationPaused;

        private bool _pausedByVipResult;


        public WaveController Controller { get; private set; }

        internal VipVisit Vip { get; private set; }

        internal VipServiceRegistry VipServices { get; private set; }

        internal WaveCatalog Settings => Catalog;


        private void Awake()
        {
            if (Catalog == null)
            {
                Debug.LogError($"{nameof(WaveControllerBehaviour)} on '{name}': WaveCatalog is not assigned.", this);
                enabled = false;

                return;
            }

            if (!Catalog.TryValidate(out string error))
            {
                Debug.LogError($"{nameof(WaveControllerBehaviour)} on '{name}': Invalid WaveCatalog: {error}", this);
                enabled = false;

                return;
            }

#if UNITY_EDITOR
            Controller = new WaveController(Catalog, Mathf.Clamp(StartFromWave, 1, WaveCatalog.RequiredWaveCount));
#else
            Controller = new WaveController(Catalog);
#endif
            if (VipSettings != null)
            {
                VipServices = GetComponent<VipServiceRegistry>();
                Vip = VipSettings.CreateVisit(VipServices);
            }
        }


        private void Update()
        {
            if (Controller == null)
                return;

            Controller.AdvanceTime(Time.deltaTime);
            Vip?.AdvanceTime(Controller.SimulationDeltaSeconds);
        }


        internal void SetVipResultOpen(bool open)
        {
            if (Controller == null)
                return;

            if (open)
            {
                if (!_pausedByVipResult && Controller.State == WaveState.WaveActive)
                    _pausedByVipResult = Controller.TryPause();

                return;
            }

            if (!_pausedByVipResult)
                return;

            _pausedByVipResult = false;
            if (_applicationPaused)
                _pausedByApplication = true;
            else
                Controller.TryResume();
        }


        private void OnApplicationPause(bool paused)
        {
            _applicationPaused = paused;
            if (Controller == null)
                return;

            if (paused)
            {
                if (!_pausedByApplication)
                    _pausedByApplication = Controller.TryPause();
            }
            else if (_pausedByApplication)
            {
                _pausedByApplication = false;
                Controller.TryResume();
            }
        }
    }
}
