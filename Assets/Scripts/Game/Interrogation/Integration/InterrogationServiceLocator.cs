using System;
using System.IO;
using UnityEngine;

namespace PoliceSimulation.Interrogation.Integration
{
    public class InterrogationServiceLocator : MonoBehaviour
    {
        private static InterrogationServiceLocator _instance;
        public static InterrogationServiceLocator Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("InterrogationServiceLocator");
                    DontDestroyOnLoad(go);
                    _instance = go.AddComponent<InterrogationServiceLocator>();
                    _instance.Initialize();
                }
                return _instance;
            }
        }

        public static bool HasInstance => _instance != null;

        public CaseData CaseData { get; private set; }
        public TuningData Tuning { get; private set; }
        public InterrogationLlmSettings LlmSettings { get; private set; }
        public InMemoryConversationStateStore Store { get; private set; }
        public StructuredLogger Logger { get; private set; }
        public LmStudioClient LlmClient { get; private set; }
        public InterrogationController Controller { get; private set; }
        public JsonSaveRepository SaveRepository { get; private set; }

        private bool _initialized;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);
            Initialize();
        }

        public void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            var caseDef = Resources.Load<CaseDefinition>("Interrogation/WarehouseCaseDefinition");
            CaseData = caseDef != null ? caseDef.data : WarehouseCaseFactory.CreateWarehouseCase();

            var tuningAsset = Resources.Load<InterrogationTuning>("Interrogation/InterrogationTuning");
            Tuning = tuningAsset != null ? tuningAsset.data : new TuningData();

            LlmSettings = Resources.Load<InterrogationLlmSettings>("Interrogation/InterrogationLlmSettings");
            if (LlmSettings == null)
            {
                LlmSettings = ScriptableObject.CreateInstance<InterrogationLlmSettings>();
                LlmSettings.baseUrl = "http://127.0.0.1:1234/v1";
                LlmSettings.modelId = "qwen2.5-7b-instruct-1m";
            }

            Store = new InMemoryConversationStateStore(CaseData, Tuning, "warehouse_inst_01");
            // Default team capability for witness protection in MVP demo
            Store.GrantCapability("witness_protection");

            Logger = new StructuredLogger();
            LlmClient = new LmStudioClient(LlmSettings);
            Controller = new InterrogationController(Store, LlmClient, Logger, LlmSettings.skipAuthoredLlmSelector);
            SaveRepository = new JsonSaveRepository();

            HostMigrationManager.Migrated += OnHostMigrated;
        }

        private void OnHostMigrated(Fusion.NetworkRunner runner)
        {
            // MVP: Host migration closes active interrogation sessions cleanly rather than silently resetting state.
            Controller?.CloseAllSessions();
            Debug.LogWarning("[Interrogation] Host migration occurred: active interrogation sessions were closed (full host migration transfer is not supported in MVP).");
        }

        public string DefaultSavePath => Path.Combine(Application.persistentDataPath, "interrogation_save.json");

        public bool SaveState(out string error)
        {
            var root = Store.ExportSave();
            return SaveRepository.TrySave(DefaultSavePath, root, out error);
        }

        public bool LoadState(out string error)
        {
            if (SaveRepository.TryLoad(DefaultSavePath, 1, out var root, out error))
            {
                Controller.CloseAllSessions();
                Store.ImportSave(root);
                return true;
            }
            return false;
        }

        private void OnDestroy()
        {
            HostMigrationManager.Migrated -= OnHostMigrated;
            if (_instance == this)
            {
                Controller?.CloseAllSessions();
                LlmClient?.Dispose();
                _instance = null;
            }
        }
    }
}
