using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PoliceInterrogation.Editor
{
    /// <summary>
    /// Streamlined Editor window for inspecting the 6-SO case model,
    /// viewing the NPC Knowledge Matrix, previewing RAG documents offline, and running validation.
    /// </summary>
    public class InterrogationCaseEditorWindow : EditorWindow
    {
        private enum DesignerTab
        {
            Overview = 0,
            KnowledgeMatrix = 1,
            RAGPreview = 2,
            Validation = 3
        }

        private static readonly string[] TabLabels =
        {
            "Overview", "NPC Knowledge Matrix", "RAG Document Preview", "Validation"
        };

        private CaseDefinitionSO _caseDef;
        private AISettingsSO _aiSettings;
        private DesignerTab _activeTab = DesignerTab.Overview;
        private Vector2 _mainScroll;
        private Vector2 _matrixScroll;

        private IReadOnlyList<RAGDocument> _previewDocs;
        private string _ragNpcFilter = "ALL";
        private int _ragTypeFilter = -1;
        private string _ragSearchFilter = string.Empty;

        private ValidationReport _validationReport;
        private bool _showErrors = true;
        private bool _showWarnings = true;
        private bool _showInfo = true;

        [MenuItem("Tools/Interrogation/Case Designer")]
        public static void ShowWindow()
        {
            OpenTab(DesignerTab.Overview);
        }

        [MenuItem("Tools/Interrogation/Preview RAG Documents")]
        public static void ShowRagPreviewWindow()
        {
            OpenTab(DesignerTab.RAGPreview);
        }

        private static void OpenTab(DesignerTab tab)
        {
            var window = GetWindow<InterrogationCaseEditorWindow>("Case Designer");
            window.minSize = new Vector2(880f, 540f);
            window.TryLoadDefaults();
            window._activeTab = tab;
            if (tab == DesignerTab.RAGPreview) window.BuildRagPreview();
            if (tab == DesignerTab.Validation) window.RunValidation();
        }

        private void OnEnable()
        {
            TryLoadDefaults();
        }

        private void TryLoadDefaults()
        {
            if (_caseDef == null)
            {
                string[] guids = AssetDatabase.FindAssets("t:CaseDefinitionSO");
                if (guids.Length > 0)
                {
                    _caseDef = AssetDatabase.LoadAssetAtPath<CaseDefinitionSO>(AssetDatabase.GUIDToAssetPath(guids[0]));
                }
            }

            if (_aiSettings == null)
            {
                string[] aiGuids = AssetDatabase.FindAssets("t:AISettingsSO");
                if (aiGuids.Length > 0)
                {
                    _aiSettings = AssetDatabase.LoadAssetAtPath<AISettingsSO>(AssetDatabase.GUIDToAssetPath(aiGuids[0]));
                }
            }
        }

        private void OnGUI()
        {
            DrawTopToolbar();

            _mainScroll = EditorGUILayout.BeginScrollView(_mainScroll);
            if (_caseDef == null)
            {
                EditorGUILayout.HelpBox(
                    "No CaseDefinitionSO selected. Assign one above or click 'Create Case 001 Assets'.",
                    MessageType.Info);
            }
            else
            {
                switch (_activeTab)
                {
                    case DesignerTab.Overview: DrawOverviewTab(); break;
                    case DesignerTab.KnowledgeMatrix: DrawKnowledgeMatrixTab(); break;
                    case DesignerTab.RAGPreview: DrawRagPreviewTab(); break;
                    case DesignerTab.Validation: DrawValidationTab(); break;
                }
            }
            EditorGUILayout.EndScrollView();
        }

        private void DrawTopToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            EditorGUILayout.LabelField("Case:", GUILayout.Width(38));
            CaseDefinitionSO nextCase = (CaseDefinitionSO)EditorGUILayout.ObjectField(_caseDef, typeof(CaseDefinitionSO), false, GUILayout.Width(210));
            if (nextCase != _caseDef)
            {
                _caseDef = nextCase;
                _previewDocs = null;
                _validationReport = null;
            }

            if (_aiSettings != null && GUILayout.Button("AI Settings", EditorStyles.toolbarButton, GUILayout.Width(82)))
            {
                PingAndInspect(_aiSettings);
            }

            GUILayout.Space(8);
            int nextTab = GUILayout.Toolbar((int)_activeTab, TabLabels, EditorStyles.toolbarButton);
            if (nextTab != (int)_activeTab)
            {
                _activeTab = (DesignerTab)nextTab;
                if (_activeTab == DesignerTab.RAGPreview && _previewDocs == null) BuildRagPreview();
                if (_activeTab == DesignerTab.Validation && _validationReport == null) RunValidation();
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Create Case 001", EditorStyles.toolbarButton, GUILayout.Width(105)))
            {
                GenerationReport rep = Case001AssetGenerator.GenerateCase001(overwriteExisting: false);
                _caseDef = rep.CaseAsset;
                _aiSettings = rep.AISettingsAsset;
                _previewDocs = null;
                _validationReport = null;
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DrawOverviewTab()
        {
            EditorGUILayout.LabelField($"{_caseDef.DisplayName} ({_caseDef.Id})", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(_caseDef.description, EditorStyles.wordWrappedLabel);
            EditorGUILayout.Space(8);

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("6-SO Architecture Summary", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"NPCs: {Count(_caseDef.npcs)}   |   Facts: {Count(_caseDef.facts)}   |   Evidence: {Count(_caseDef.evidence)}   |   Deals: {Count(_caseDef.deals)}");
            EditorGUILayout.LabelField($"Locations: {Count(_caseDef.locations)}   |   Progression Rules: {Count(_caseDef.progression)}   |   Objectives: {Count(_caseDef.objectives)}   |   Endings: {Count(_caseDef.endings)}");
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(6);
            DrawAssetSection("NPC Profiles", _caseDef.npcs);
            DrawAssetSection("Case Facts", _caseDef.facts);
            DrawAssetSection("Evidence", _caseDef.evidence);
            DrawAssetSection("Deals", _caseDef.deals);
        }

        private void DrawAssetSection<T>(string title, List<T> items) where T : GameDataSO
        {
            EditorGUILayout.LabelField($"{title} ({Count(items)})", EditorStyles.boldLabel);
            if (items == null) return;
            for (int i = 0; i < items.Count; i++)
            {
                T item = items[i];
                EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
                if (item == null)
                {
                    EditorGUILayout.LabelField($"[{i}] <Null>");
                }
                else
                {
                    EditorGUILayout.LabelField(item.Id, GUILayout.Width(150));
                    EditorGUILayout.LabelField(item.DisplayName, GUILayout.ExpandWidth(true));
                    if (GUILayout.Button("Ping", GUILayout.Width(50))) EditorGUIUtility.PingObject(item);
                    if (GUILayout.Button("Inspect", GUILayout.Width(60))) PingAndInspect(item);
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.Space(4);
        }

        private void DrawKnowledgeMatrixTab()
        {
            EditorGUILayout.LabelField("NPC Knowledge Matrix (Stored Directly on NPCProfileSO)", EditorStyles.boldLabel);
            if (_caseDef.npcs == null || _caseDef.facts == null || _caseDef.npcs.Count == 0 || _caseDef.facts.Count == 0)
            {
                EditorGUILayout.HelpBox("Assign NPCs and Facts to view the Knowledge Matrix.", MessageType.Info);
                return;
            }

            _matrixScroll = EditorGUILayout.BeginScrollView(_matrixScroll, GUILayout.Height(420));
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Fact \\ NPC", EditorStyles.boldLabel, GUILayout.Width(210));
            for (int n = 0; n < _caseDef.npcs.Count; n++)
            {
                NPCProfileSO npc = _caseDef.npcs[n];
                string header = npc != null ? $"{npc.DisplayName}\n({npc.Id})" : "<Null>";
                if (GUILayout.Button(header, EditorStyles.miniButton, GUILayout.Width(130), GUILayout.Height(34)))
                {
                    PingAndInspect(npc);
                }
            }
            EditorGUILayout.EndHorizontal();

            for (int f = 0; f < _caseDef.facts.Count; f++)
            {
                CaseFactSO fact = _caseDef.facts[f];
                if (fact == null) continue;

                EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
                if (GUILayout.Button($"{fact.Id}: {fact.factTitle}", EditorStyles.label, GUILayout.Width(210)))
                {
                    PingAndInspect(fact);
                }

                for (int n = 0; n < _caseDef.npcs.Count; n++)
                {
                    NPCProfileSO npc = _caseDef.npcs[n];
                    KnowledgeEntry entry = npc != null ? npc.FindKnowledgeForFact(fact.Id, _caseDef.Id) : null;
                    if (entry == null)
                    {
                        EditorGUILayout.LabelField("—", EditorStyles.centeredGreyMiniLabel, GUILayout.Width(130));
                    }
                    else
                    {
                        Color prev = GUI.backgroundColor;
                        GUI.backgroundColor = new Color(0.65f, 0.92f, 0.72f);
                        if (GUILayout.Button($"{entry.knowledgeType}\n[{FormatLevels(entry)}]", GUILayout.Width(130), GUILayout.Height(32)))
                        {
                            PingAndInspect(npc);
                        }
                        GUI.backgroundColor = prev;
                    }
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();
        }

        private void DrawRagPreviewTab()
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Offline RAG Document Preview (No LM Studio Required)", EditorStyles.boldLabel);
            if (GUILayout.Button("Rebuild Preview", GUILayout.Width(130))) BuildRagPreview();
            EditorGUILayout.EndHorizontal();

            if (_previewDocs == null) BuildRagPreview();

            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            _ragSearchFilter = EditorGUILayout.TextField("Search", _ragSearchFilter, GUILayout.Width(280));
            _ragNpcFilter = EditorGUILayout.TextField("NPC ID (or ALL)", _ragNpcFilter, GUILayout.Width(220));
            string[] typeOptions = { "All Types", "CaseKnowledge", "EvidenceObservation", "CoverStory", "DialogueExample" };
            int popupIdx = _ragTypeFilter + 1;
            int nextIdx = EditorGUILayout.Popup("Type", popupIdx, typeOptions, GUILayout.Width(230));
            _ragTypeFilter = nextIdx - 1;
            EditorGUILayout.EndHorizontal();

            if (_previewDocs == null) return;

            int shown = 0;
            for (int i = 0; i < _previewDocs.Count; i++)
            {
                RAGDocument doc = _previewDocs[i];
                if (!MatchesRagFilter(doc)) continue;
                shown++;

                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.LabelField($"{doc.documentId}  [{doc.documentType}]  (Level: {doc.disclosureLevel}, Truth: {doc.truthStatus})", EditorStyles.boldLabel);
                EditorGUILayout.LabelField($"NPC: {(string.IsNullOrEmpty(doc.npcId) ? "<Global>" : doc.npcId)}  |  Fact: {(string.IsNullOrEmpty(doc.factId) ? "-" : doc.factId)}  |  Source: {doc.sourceType}:{doc.sourceId}");
                EditorGUILayout.LabelField($"Content: {doc.content}", EditorStyles.wordWrappedLabel);
                EditorGUILayout.LabelField($"SearchText: {doc.searchText}", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField($"Keywords: [{string.Join(", ", doc.keywords ?? Array.Empty<string>())}]  |  Hash: {doc.contentHash}", EditorStyles.miniLabel);
                EditorGUILayout.EndVertical();
            }

            EditorGUILayout.LabelField($"Showing {shown} of {_previewDocs.Count} generated RAG documents.", EditorStyles.miniLabel);
        }

        private void DrawValidationTab()
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Case Data Validation", EditorStyles.boldLabel);
            if (GUILayout.Button("Run Validation", GUILayout.Width(130))) RunValidation();
            if (GUILayout.Button("Assign Missing IDs", GUILayout.Width(140)))
            {
                StableIdUtility.AssignMissingIds();
                RunValidation();
            }
            EditorGUILayout.EndHorizontal();

            if (_validationReport == null) RunValidation();
            if (_validationReport == null) return;

            MessageType summaryType = _validationReport.ErrorCount > 0
                ? MessageType.Error
                : (_validationReport.WarningCount > 0 ? MessageType.Warning : MessageType.Info);
            EditorGUILayout.HelpBox(
                $"Errors: {_validationReport.ErrorCount}  |  Warnings: {_validationReport.WarningCount}  |  Info: {_validationReport.InfoCount}",
                summaryType);

            EditorGUILayout.BeginHorizontal();
            _showErrors = GUILayout.Toggle(_showErrors, $"Errors ({_validationReport.ErrorCount})", "Button", GUILayout.Width(110));
            _showWarnings = GUILayout.Toggle(_showWarnings, $"Warnings ({_validationReport.WarningCount})", "Button", GUILayout.Width(120));
            _showInfo = GUILayout.Toggle(_showInfo, $"Info ({_validationReport.InfoCount})", "Button", GUILayout.Width(100));
            EditorGUILayout.EndHorizontal();

            for (int i = 0; i < _validationReport.Issues.Count; i++)
            {
                ValidationIssue issue = _validationReport.Issues[i];
                if (issue.severity == ValidationSeverity.Error && !_showErrors) continue;
                if (issue.severity == ValidationSeverity.Warning && !_showWarnings) continue;
                if (issue.severity == ValidationSeverity.Info && !_showInfo) continue;

                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField($"[{issue.severity}] {issue.errorCode} — {issue.fieldName}", EditorStyles.boldLabel);
                if (issue.asset != null && GUILayout.Button("Inspect", GUILayout.Width(64))) PingAndInspect(issue.asset);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.LabelField(issue.description, EditorStyles.wordWrappedLabel);
                if (!string.IsNullOrWhiteSpace(issue.suggestedCorrection))
                {
                    EditorGUILayout.LabelField($"Suggestion: {issue.suggestedCorrection}", EditorStyles.miniLabel);
                }
                EditorGUILayout.EndVertical();
            }
        }

        private void BuildRagPreview()
        {
            var builder = new RAGDocumentBuilder();
            _previewDocs = _caseDef != null ? builder.Build(_caseDef) : Array.Empty<RAGDocument>();
        }

        private void RunValidation()
        {
            _validationReport = CaseDataValidator.Validate(_caseDef, checkProjectWideDuplicates: true);
        }

        private bool MatchesRagFilter(RAGDocument doc)
        {
            if (doc == null) return false;
            if (!string.IsNullOrWhiteSpace(_ragNpcFilter) &&
                !string.Equals(_ragNpcFilter.Trim(), "ALL", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(doc.npcId, _ragNpcFilter.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (_ragTypeFilter >= 0 && (int)doc.documentType != _ragTypeFilter) return false;

            if (!string.IsNullOrWhiteSpace(_ragSearchFilter))
            {
                string q = _ragSearchFilter.Trim();
                bool hit = (doc.documentId != null && doc.documentId.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                           (doc.content != null && doc.content.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                           (doc.searchText != null && doc.searchText.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
                if (!hit) return false;
            }
            return true;
        }

        private static string FormatLevels(KnowledgeEntry entry)
        {
            if (entry.disclosures == null || entry.disclosures.Count == 0) return "None";
            var tags = new List<string>();
            for (int i = 0; i < entry.disclosures.Count; i++)
            {
                if (entry.disclosures[i] != null) tags.Add(entry.disclosures[i].level.ToString());
            }
            return string.Join(",", tags);
        }

        private static int Count<T>(List<T> list) => list != null ? list.Count : 0;

        private static void PingAndInspect(UnityEngine.Object obj)
        {
            if (obj == null) return;
            Selection.activeObject = obj;
            EditorGUIUtility.PingObject(obj);
        }
    }
}
