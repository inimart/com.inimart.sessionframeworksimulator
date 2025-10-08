using System;
using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SessionFramework.Runtime;
using SessionFramework.IO;
using SessionFramework.DataModels;
using SessionFramework.Core;

public class SessionSimulatorWindow : EditorWindow
{
    private ProjectData _projectDataForSimulator; 
    private ActionsMngSimulator _actionsMngSimulator; 
    
    private SessionRuntimeConfigurationSO _runtimeConfig;
    private const string ConfigAssetName = "SessionFrameworkRuntimeConfig";

    private Vector2 _flowScrollPosition = Vector2.zero;
    private Vector2 _detailsScrollPosition = Vector2.zero;
    private Vector2 _consoleScrollPosition = Vector2.zero;

    private string _consoleText = "";
    private int _selectedSessionIndexInUI = -1; 
    private bool _isObservingRuntime = false;
    private HashSet<int> _collapsedSteps = new HashSet<int>();
    private double _lastRepaintTime = 0;
    private const double REPAINT_INTERVAL = 0.1; // Repaint only 10 times per second max

    private GUIStyle _styleEnabledActionText;
    private GUIStyle _styleDisabledActionText;
    private GUIStyle _styleCompletedActionText;
    private GUIStyle _styleBaseCard;
    private GUIStyle _styleStepBox;
    private GUIStyle _styleBoldLabel;
    private GUIStyle _styleConsoleTextArea;
    private bool _stylesInitialized = false;
    
    private Texture2D _disabledStepTexture;
    private Texture2D _highlightStepTexture;
    private Texture2D _inactiveStepTexture;
    private Dictionary<Color, Dictionary<ActionNodeDisplayState, Texture2D>> _cardBackgroundTextures = new Dictionary<Color, Dictionary<ActionNodeDisplayState, Texture2D>>();

    private Color[] _branchColors = new Color[] {
        new Color(0.2f, 0.5f, 0.9f, 1f),    // Strong blue
        new Color(0.2f, 0.8f, 0.2f, 1f),    // Strong green  
        new Color(0.9f, 0.5f, 0.2f, 1f),    // Strong orange
        new Color(0.7f, 0.2f, 0.7f, 1f),    // Strong purple
        new Color(0.9f, 0.7f, 0.1f, 1f),    // Strong yellow
        new Color(0.1f, 0.7f, 0.6f, 1f),    // Strong cyan
        new Color(0.9f, 0.2f, 0.5f, 1f)     // Strong pink
    };
    private Color _selectedActionBorderColor = new Color(0.95f, 0.5f, 0.05f, 1f); 
    private Color _currentStepHighlightColor = new Color(1f, 1f, 0.75f, 0.35f); 
    private const float NODE_INDENT_STEP = 20f; 

    [MenuItem("Tools/SessionFramework/Session Simulator")]
    public static void ShowWindow()
    {
        SessionSimulatorWindow window = GetWindow<SessionSimulatorWindow>("Session Simulator");
        window.minSize = new Vector2(800, 600); 
        window.titleContent = new GUIContent("Session Simulator");
    }

    private void OnEnable()
    {
        LoadRuntimeConfig(); 
        InitializeSimulatorBase(); 
        
        ActionsMng.OnRuntimeSessionInitialized += HandleRuntimeSessionInitialized;
        ActionsMng.OnRuntimeStateUpdated += HandleRuntimeStateUpdated; // Corrected event name

        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        EditorApplication.update += EditorUpdate; 

        _stylesInitialized = false; 
        if(string.IsNullOrEmpty(_consoleText)) LogToConsole("Session Simulator initialized.", false);
        
        UpdateObservingStateAndSync();
    }
    
    private void OnDisable()
    {
        ActionsMng.OnRuntimeSessionInitialized -= HandleRuntimeSessionInitialized;
        ActionsMng.OnRuntimeStateUpdated -= HandleRuntimeStateUpdated; // Corrected event name
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.update -= EditorUpdate;

        UnsubscribeFromActionsMngSimulatorEvents();
    }

    private void EditorUpdate()
    {
        if (_isObservingRuntime)
        {
            // Limit repaint frequency to avoid performance issues
            double currentTime = EditorApplication.timeSinceStartup;
            if (currentTime - _lastRepaintTime >= REPAINT_INTERVAL)
            {
                _lastRepaintTime = currentTime;
                Repaint();
            }
        }
    }

    private void UpdateObservingStateAndSync()
    {
        bool nowObserving = EditorApplication.isPlaying && ActionsMng.Instance != null;
        if (nowObserving != _isObservingRuntime)
        {
            _isObservingRuntime = nowObserving;
            LogToConsole(_isObservingRuntime ? "OBSERVING runtime." : "STOPPED observing runtime.", false);
        }
        if (_isObservingRuntime) SyncWithRuntimeState();
    }

    private void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        UpdateObservingStateAndSync();
        if (state == PlayModeStateChange.ExitingPlayMode || state == PlayModeStateChange.EnteredEditMode)
        {
            InitializeSimulatorBase();
        }
        Repaint();
    }
    
    private void SyncWithRuntimeState()
    {
        if (!_isObservingRuntime || ActionsMng.Instance == null || ActionsMng.Instance.FullProjectData == null)
        {
            return;
        }

        ProjectData runtimePD = ActionsMng.Instance.FullProjectData;
        string runtimeSessionName = ActionsMng.Instance.CurrentSessionGraph?.sessionName;

        if (_actionsMngSimulator == null || _actionsMngSimulator.FullProjectData != runtimePD)
        {
            _projectDataForSimulator = runtimePD;
            UnsubscribeFromActionsMngSimulatorEvents();
            _actionsMngSimulator = new ActionsMngSimulator(_projectDataForSimulator);
            SubscribeToActionsMngSimulatorEvents();
            LogToConsole("Simulator re-initialized with runtime ProjectData.", false);
        }

        if (_actionsMngSimulator.CurrentSessionGraph?.sessionName != runtimeSessionName)
        {
            if (!string.IsNullOrEmpty(runtimeSessionName))
            {
                _actionsMngSimulator.LoadSession(runtimeSessionName);
                 if (_runtimeConfig?.actionSessionNames != null) 
                {
                    _selectedSessionIndexInUI = _runtimeConfig.actionSessionNames.IndexOf(runtimeSessionName);
                    if (_selectedSessionIndexInUI < 0 && _runtimeConfig.actionSessionNames.Any()) _selectedSessionIndexInUI = 0;
                }
            }
            else
            {
                _actionsMngSimulator.LoadSession(null); 
                 _selectedSessionIndexInUI = -1;
            }
        }
        
        // Corrected: Use public properties from ActionsMng.Instance
        _actionsMngSimulator.ForceSyncState(
            ActionsMng.Instance.CurrentStepIndex,
            ActionsMng.Instance.ActiveNodeIds_Public,          // Corrected
            ActionsMng.Instance.DisabledNodeIds_Public,        // Corrected
            ActionsMng.Instance.CompletedNodeIds_Public,       // Corrected
            ActionsMng.Instance.ExecutionScopeStack_Public     // Corrected
        );
        LogToConsole("Simulator state synced with runtime.", false);
        Repaint();
    }

    private void HandleRuntimeSessionInitialized(ProjectData runtimeProjectData, string runtimeSessionName)
    {
        if (!_isObservingRuntime || runtimeProjectData == null) return;

        LogToConsole($"Runtime Session Initialized: Project '{runtimeProjectData.projectMetadata?.projectName}', Session '{runtimeSessionName ?? "None"}'. Updating simulator.", false);
        _projectDataForSimulator = runtimeProjectData; 

        UnsubscribeFromActionsMngSimulatorEvents(); 
        _actionsMngSimulator = new ActionsMngSimulator(_projectDataForSimulator);
        SubscribeToActionsMngSimulatorEvents();

        if (!string.IsNullOrEmpty(runtimeSessionName))
        {
            _actionsMngSimulator.LoadSession(runtimeSessionName);
            if (_runtimeConfig?.actionSessionNames != null)
            {
                _selectedSessionIndexInUI = _runtimeConfig.actionSessionNames.IndexOf(runtimeSessionName);
                 if (_selectedSessionIndexInUI < 0 && _runtimeConfig.actionSessionNames.Any()) _selectedSessionIndexInUI = 0;
            }
        } else {
            _actionsMngSimulator.LoadSession(null); 
            _selectedSessionIndexInUI = -1;
        }
        Repaint();
    }

    // Corrected to match the new event signature from ActionsMng
    private void HandleRuntimeStateUpdated(string lastCompletedNodeId, int currentStep, 
                                           List<string> activeIds, List<string> disabledIds, List<string> completedIds, List<string> scopeStack)
    {
        if (!_isObservingRuntime || _actionsMngSimulator == null || _actionsMngSimulator.FullProjectData == null) return;
        
        _actionsMngSimulator.ForceSyncState(currentStep, activeIds, disabledIds, completedIds, scopeStack); // Corrected call
        Repaint();
    }

    private void InitializeSimulatorBase() 
    {
        if (_runtimeConfig != null && !string.IsNullOrEmpty(_runtimeConfig.actionSessionsJsonSourcePath))
        {
            LoadProjectDataFromConfigForSimulator(); 
        }
        else
        {
            _projectDataForSimulator = null;
            UnsubscribeFromActionsMngSimulatorEvents();
            _actionsMngSimulator = null;
        }
    }
    
    private void LoadRuntimeConfig()
    {
        _runtimeConfig = Resources.Load<SessionRuntimeConfigurationSO>(ConfigAssetName);
        if (_runtimeConfig == null)
        {
            LogToConsole($"INFO: '{ConfigAssetName}.asset' not found in Resources. Simulator will operate independently.", false);
        }
    }

    private void LoadProjectDataFromConfigForSimulator() 
    {
        if (_runtimeConfig == null || string.IsNullOrEmpty(_runtimeConfig.actionSessionsJsonSourcePath))
        {
            _projectDataForSimulator = null; 
            if (_actionsMngSimulator != null) _actionsMngSimulator.LoadSession(null); 
            LogToConsole("Cannot load project data for simulator: Runtime config or JSON source path is not set.", false);
            return;
        }

        string projectRoot = Application.dataPath.Replace("/Assets", "");
        string fullPath = Path.Combine(projectRoot, _runtimeConfig.actionSessionsJsonSourcePath);
        fullPath = Path.GetFullPath(fullPath);

        if (System.IO.File.Exists(fullPath))
        {
            ProjectData tempData = JsonProjectLoader.LoadProjectFromFile(fullPath);
            if (tempData != null)
            {
                _projectDataForSimulator = tempData;
                UnsubscribeFromActionsMngSimulatorEvents(); 
                _actionsMngSimulator = new ActionsMngSimulator(_projectDataForSimulator);
                SubscribeToActionsMngSimulatorEvents();
                LogToConsole($"Simulator project data loaded from: {_runtimeConfig.actionSessionsJsonSourcePath}", false);

                if (_runtimeConfig.actionSessionNames != null && _runtimeConfig.actionSessionNames.Any())
                {
                    bool currentSessionStillValid = false;
                    if (_actionsMngSimulator.CurrentSessionGraph != null && _runtimeConfig.actionSessionNames.Contains(_actionsMngSimulator.CurrentSessionGraph.sessionName)) {
                        _selectedSessionIndexInUI = _runtimeConfig.actionSessionNames.IndexOf(_actionsMngSimulator.CurrentSessionGraph.sessionName);
                        currentSessionStillValid = true;
                    }

                    if (!currentSessionStillValid) {
                        _selectedSessionIndexInUI = 0; 
                        _actionsMngSimulator.LoadSession(_runtimeConfig.actionSessionNames[_selectedSessionIndexInUI]);
                    }
                } else {
                    _selectedSessionIndexInUI = -1;
                     if (_actionsMngSimulator != null) _actionsMngSimulator.LoadSession(null);
                }
            }
            else {
                _projectDataForSimulator = null;
                LogToConsole($"ERROR: Failed to parse project data for simulator from: {fullPath}", false);
            }
        }
        else
        {
            _projectDataForSimulator = null;
            LogToConsole($"ERROR: JSON file not found for simulator at configured path: {fullPath}", false);
        }
        Repaint();
    }

    private void SubscribeToActionsMngSimulatorEvents() 
    {
        if (_actionsMngSimulator != null)
        {
            _actionsMngSimulator.OnSimulationStateChanged -= HandleSimulatorStateChanged; 
            _actionsMngSimulator.OnSimulationStateChanged += HandleSimulatorStateChanged;
            _actionsMngSimulator.OnActionStatusLog -= HandleSimulatorLog; 
            _actionsMngSimulator.OnActionStatusLog += HandleSimulatorLog; 
        }
    }

    private void UnsubscribeFromActionsMngSimulatorEvents() 
    {
         if (_actionsMngSimulator != null)
        {
            _actionsMngSimulator.OnSimulationStateChanged -= HandleSimulatorStateChanged;
            _actionsMngSimulator.OnActionStatusLog -= HandleSimulatorLog;
        }
    }

    private void HandleSimulatorStateChanged() 
    {
        Repaint();
    }

    private void HandleSimulatorLog(string message) 
    {
        LogToConsole(message); 
    }

    private void InitializeStyles()
    {
        if (_stylesInitialized && _styleBoldLabel != null) return;
        _styleBoldLabel = new GUIStyle(EditorStyles.boldLabel);
        _styleBaseCard = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleCenter, wordWrap = true, fixedHeight = 38, fixedWidth = 105, margin = new RectOffset(2,2,2,2), padding = new RectOffset(3,3,3,3) };
        _styleEnabledActionText = new GUIStyle(_styleBaseCard) { fontStyle = FontStyle.Bold, normal = { textColor = Color.black } };
        _styleDisabledActionText = new GUIStyle(_styleBaseCard) { normal = { textColor = new Color(0.5f, 0.5f, 0.5f) } };
        _styleCompletedActionText = new GUIStyle(_styleBaseCard) { normal = { textColor = new Color(0.6f, 0.05f, 0.05f) }, fontStyle = FontStyle.Italic };
        _styleStepBox = new GUIStyle(EditorStyles.helpBox) { padding = new RectOffset(6, 6, 6, 6), margin = new RectOffset(3, 3, 6, 6) };
        _styleConsoleTextArea = new GUIStyle(EditorStyles.textArea) { wordWrap = true, richText = true };
        
        // Create reusable textures
        _disabledStepTexture = new Texture2D(1, 1);
        _disabledStepTexture.SetPixel(0, 0, new Color(0.1f, 0.1f, 0.1f, 1f)); // Black for disabled (unchecked)
        _disabledStepTexture.Apply();
        
        _inactiveStepTexture = new Texture2D(1, 1);
        _inactiveStepTexture.SetPixel(0, 0, new Color(0.3f, 0.3f, 0.3f, 1f)); // Gray for inactive
        _inactiveStepTexture.Apply();
        
        _highlightStepTexture = new Texture2D(1, 1);
        _highlightStepTexture.SetPixel(0, 0, _currentStepHighlightColor);
        _highlightStepTexture.Apply();
        
        _stylesInitialized = true;
    }

    void OnGUI()
    {
        if (!_stylesInitialized) InitializeStyles();

        _isObservingRuntime = EditorApplication.isPlaying && ActionsMng.Instance != null; 

        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUI.enabled = !_isObservingRuntime; 
        if (GUILayout.Button("Reload Config & Project", EditorStyles.toolbarButton, GUILayout.Width(160)))
        {
            LoadRuntimeConfig(); 
            if (_runtimeConfig != null) InitializeSimulatorBase(); 
            else LogToConsole("Failed to reload: Runtime Config SO not found.", false);
        }
        GUI.enabled = true;
        GUILayout.FlexibleSpace();
        
        EditorGUILayout.LabelField(_isObservingRuntime ? "OBSERVING RUNTIME" : "SIMULATOR MODE", EditorStyles.boldLabel);

        bool isSessionLogicActive = _actionsMngSimulator?.CurrentSessionGraph != null;
        bool isActionSelected = isSessionLogicActive && !string.IsNullOrEmpty(_actionsMngSimulator.CurrentSelectedActionNodeId);
        bool canSimulateSelectedAction = isActionSelected && _actionsMngSimulator.IsActionCurrentlyEnabled(_actionsMngSimulator.CurrentSelectedActionNodeId);

        GUI.enabled = canSimulateSelectedAction && !_isObservingRuntime; 
        if (GUILayout.Button("Simulate Action (S)", EditorStyles.toolbarButton, GUILayout.Width(140)))
        {
            _actionsMngSimulator?.SimulateCompleteSelectedAction();
        }
        
        GUI.enabled = isSessionLogicActive && _actionsMngSimulator.CurrentStepIndex >= 0 && 
                      (_actionsMngSimulator.CurrentSessionGraph != null && _actionsMngSimulator.CurrentStepIndex < _actionsMngSimulator.CurrentSessionGraph.steps.Count) && 
                      !_actionsMngSimulator.IsCurrentStepCompleted() && !_isObservingRuntime; 
        if (GUILayout.Button("Simulate Step", EditorStyles.toolbarButton, GUILayout.Width(120)))
        {
            _actionsMngSimulator?.SimulateCompleteCurrentStep();
        }

        GUI.enabled = isSessionLogicActive && !_isObservingRuntime; 
        if (GUILayout.Button("Restart Sim", EditorStyles.toolbarButton, GUILayout.Width(100)))
        {
            _actionsMngSimulator?.RestartSimulation();
        }
        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();

        Event e = Event.current;
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.S && GUI.enabled && canSimulateSelectedAction && !_isObservingRuntime) 
        {
            _actionsMngSimulator?.SimulateCompleteSelectedAction();
            e.Use(); 
        }
        
        EditorGUILayout.Space(3);

        if (_runtimeConfig == null)
        {
            EditorGUILayout.HelpBox("Session Framework Runtime Configuration not found. Please create and configure it via 'Tools > Session Framework > Runtime Configurator'.", MessageType.Error);
            return;
        }
         if (string.IsNullOrEmpty(_runtimeConfig.actionSessionsJsonSourcePath) && !_isObservingRuntime)
        {
            EditorGUILayout.HelpBox("JSON path not set in Runtime Configuration. Configure it or ensure game is playing to sync from runtime.", MessageType.Warning);
        }
        if (_projectDataForSimulator == null && !_isObservingRuntime) 
        {
             EditorGUILayout.HelpBox($"Failed to load project data for simulator from configured path: '{_runtimeConfig.actionSessionsJsonSourcePath}'. Check path and file integrity, or start Play Mode to sync.", MessageType.Warning);
        }

        GUI.enabled = !_isObservingRuntime; 
        if (_runtimeConfig.actionSessionNames != null && _runtimeConfig.actionSessionNames.Any())
        {
            int previousSelectedUIIndex = _selectedSessionIndexInUI;
            _selectedSessionIndexInUI = EditorGUILayout.Popup("Select Session:", _selectedSessionIndexInUI, _runtimeConfig.actionSessionNames.ToArray());

            if (previousSelectedUIIndex != _selectedSessionIndexInUI || (_actionsMngSimulator != null && _actionsMngSimulator.CurrentSessionGraph == null))
            {
                if (_selectedSessionIndexInUI >= 0 && _selectedSessionIndexInUI < _runtimeConfig.actionSessionNames.Count)
                {
                    string newSelectedSessionName = _runtimeConfig.actionSessionNames[_selectedSessionIndexInUI];
                    if (_actionsMngSimulator == null && _projectDataForSimulator != null) { 
                        UnsubscribeFromActionsMngSimulatorEvents();
                        _actionsMngSimulator = new ActionsMngSimulator(_projectDataForSimulator);
                        SubscribeToActionsMngSimulatorEvents();
                    }
                    _actionsMngSimulator?.LoadSession(newSelectedSessionName); 
                }
            }
        }
        else if (!_isObservingRuntime) 
        {
            EditorGUILayout.LabelField("No sessions found in the configured JSON project.");
        }
        GUI.enabled = true;


        if (_actionsMngSimulator == null || _actionsMngSimulator.CurrentSessionGraph == null)
        {
            if(!_isObservingRuntime) EditorGUILayout.HelpBox("No session is currently loaded in the simulator. Select a session or ensure configuration is correct.", MessageType.Info);
            else EditorGUILayout.HelpBox("Waiting for runtime session to initialize or for a session to be loaded in Play Mode...", MessageType.Info);
        }
        else 
        {
            EditorGUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));
            EditorGUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(position.width * 0.65f), GUILayout.ExpandHeight(true)); 
            DrawFlowDisplay();
            EditorGUILayout.EndVertical();
            EditorGUILayout.BeginVertical(GUI.skin.box, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            DrawActionDetailsPanel();
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
        }
        
        EditorGUILayout.Space(3);
        DrawConsolePanel();
        EditorGUILayout.Space(3);

        if (_actionsMngSimulator != null && _actionsMngSimulator.CurrentSessionGraph != null)
        {
            EditorGUILayout.LabelField($"Session Completion: {_actionsMngSimulator.GetCompletionPercentage():F1}%", _styleBoldLabel);
        }
    }

    // DrawFlowDisplay and other UI methods remain the same, using _actionsMngSimulator
    // ... (Keep existing DrawFlowDisplay, DrawActionBranchRecursive, GetTextStyleForState, GetCardBackgroundColorForState, DrawActionDetailsPanel, FormatPropertyValue, DrawConsolePanel, LogToConsole)
    // Ensure all references to _actionsMng are _actionsMngSimulator in these methods.
    // For brevity, these methods are not repeated here but should be in your actual file.
    // Example for DrawActionBranchRecursive call:
    // _actionsMngSimulator.NotifyActionCardClicked(nodeId);
    // ActionNodeDisplayState displayState = _actionsMngSimulator.GetActionNodeState(nodeId);
    // etc.

    void DrawFlowDisplay()
    {
        EditorGUILayout.LabelField("Session Flow:", _styleBoldLabel);
        _flowScrollPosition = EditorGUILayout.BeginScrollView(_flowScrollPosition, GUILayout.ExpandHeight(true));

        if (_actionsMngSimulator?.CurrentSessionGraph?.steps == null || !_actionsMngSimulator.CurrentSessionGraph.steps.Any())
        {
            EditorGUILayout.LabelField("  (No steps in this session or simulator not ready)");
            EditorGUILayout.EndScrollView();
            return;
        }

        for (int i = 0; i < _actionsMngSimulator.CurrentSessionGraph.steps.Count; i++)
        {
            StepDefinition step = _actionsMngSimulator.CurrentSessionGraph.steps[i];
            
            // Check if step is disabled in Python tool (enabled field = false)
            bool isStepDisabledInTool = !step.enabled;
            
            // Check if step is inactive (all root actions are disabled)
            bool isStepInactive = false;
            if (step.rootNodeIds != null && step.rootNodeIds.Any() && step.enabled)
            {
                isStepInactive = true;
                foreach (string rootNodeId in step.rootNodeIds)
                {
                    if (_actionsMngSimulator.IsActionCurrentlyEnabled(rootNodeId))
                    {
                        isStepInactive = false;
                        break;
                    }
                }
            }
            
            GUIStyle currentStepBoxStyle = new GUIStyle(_styleStepBox);
            
            // Apply appropriate background
            if (isStepDisabledInTool)
            {
                // Black background for steps disabled in Python tool
                currentStepBoxStyle.normal.background = _disabledStepTexture;
            }
            else if (isStepInactive)
            {
                // Gray background for inactive steps
                currentStepBoxStyle.normal.background = _inactiveStepTexture;
            }
            else if (_actionsMngSimulator.CurrentStepIndex == i)
            {
                currentStepBoxStyle.normal.background = _highlightStepTexture;
            }
            
            EditorGUILayout.BeginVertical(currentStepBoxStyle);
            
            // Make step title clickable for collapse/expand
            string stepTitle = $"Step {i}";
            if (!string.IsNullOrEmpty(step.stepName)) stepTitle += $": {step.stepName}";
            
            bool isCollapsed = _collapsedSteps.Contains(i);
            string collapseIndicator = isCollapsed ? "▶ " : "▼ ";
            
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(collapseIndicator + stepTitle, _styleBoldLabel, GUILayout.ExpandWidth(true)))
            {
                if (_collapsedSteps.Contains(i))
                    _collapsedSteps.Remove(i);
                else
                    _collapsedSteps.Add(i);
            }
            EditorGUILayout.EndHorizontal();
            
            if (!isCollapsed)
            {
                EditorGUILayout.Space(5);

                if (step.rootNodeIds != null && step.rootNodeIds.Any())
                {
                    // Use grid-like layout similar to Python version
                    DrawActionGridForStep(step);
                }
                else { EditorGUILayout.LabelField("  (No root actions defined for this step)"); }
            }
            
            EditorGUILayout.EndVertical(); 
            EditorGUILayout.Space(8); 
        }
        EditorGUILayout.EndScrollView();
    }

    void DrawActionGridForStep(StepDefinition step)
    {
        // Create a grid-like layout similar to Python version
        EditorGUILayout.BeginHorizontal();
        
        for (int rootIdx = 0; rootIdx < step.rootNodeIds.Count; rootIdx++)
        {
            string rootNodeId = step.rootNodeIds[rootIdx];
            // Ensure each root action has a different color
            Color branchColor = _branchColors[rootIdx % _branchColors.Length];
            
            EditorGUILayout.BeginVertical(GUILayout.MinWidth(160), GUILayout.MaxWidth(200));
            DrawActionHierarchyRecursive(rootNodeId, branchColor, 0);
            EditorGUILayout.EndVertical();
            
            if (rootIdx < step.rootNodeIds.Count - 1) 
            {
                GUILayout.Space(15);
            }
        }
        
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();
    }

    void DrawActionHierarchyRecursive(string nodeId, Color branchColor, int level)
    {
        if (_actionsMngSimulator == null) return;
        ActionNode node = _actionsMngSimulator.GetNodeById(nodeId);
        if (node == null) return;

        // Draw current action card with consistent width
        DrawActionCard(node, branchColor, level);
        
        // Draw children in vertical layout with proper spacing
        if (node.childrenNodeIds != null && node.childrenNodeIds.Any())
        {
            GUILayout.Space(8);
            
            // Render all siblings at the same level horizontally with uniform height
            if (node.childrenNodeIds.Count > 1)
            {
                EditorGUILayout.BeginHorizontal();
                
                // First pass: calculate the maximum height needed for all siblings
                float maxHeight = 0f;
                foreach (string childId in node.childrenNodeIds)
                {
                    float childHeight = CalculateActionHierarchyHeight(childId, level + 1);
                    maxHeight = Mathf.Max(maxHeight, childHeight);
                }
                
                // Second pass: draw all siblings with the same height
                for (int i = 0; i < node.childrenNodeIds.Count; i++)
                {
                    EditorGUILayout.BeginVertical(GUILayout.MinWidth(160), GUILayout.Height(maxHeight));
                    DrawActionHierarchyRecursive(node.childrenNodeIds[i], branchColor, level + 1);
                    GUILayout.FlexibleSpace(); // Fill remaining space
                    EditorGUILayout.EndVertical();
                    
                    if (i < node.childrenNodeIds.Count - 1)
                    {
                        GUILayout.Space(10);
                    }
                }
                EditorGUILayout.EndHorizontal();
            }
            else
            {
                // Single child - draw directly below
                DrawActionHierarchyRecursive(node.childrenNodeIds[0], branchColor, level + 1);
            }
        }
    }

    float CalculateActionHierarchyHeight(string nodeId, int level)
    {
        if (_actionsMngSimulator == null) return 60f; // Default card height
        ActionNode node = _actionsMngSimulator.GetNodeById(nodeId);
        if (node == null) return 60f;

        float height = 60f; // Base card height
        
        // Add height for children
        if (node.childrenNodeIds != null && node.childrenNodeIds.Any())
        {
            height += 8f; // Spacing
            
            if (node.childrenNodeIds.Count > 1)
            {
                // For siblings, take the tallest child
                float maxChildHeight = 0f;
                foreach (string childId in node.childrenNodeIds)
                {
                    float childHeight = CalculateActionHierarchyHeight(childId, level + 1);
                    maxChildHeight = Mathf.Max(maxChildHeight, childHeight);
                }
                height += maxChildHeight;
            }
            else
            {
                // Single child
                height += CalculateActionHierarchyHeight(node.childrenNodeIds[0], level + 1);
            }
        }
        
        return height;
    }

    void DrawActionCard(ActionNode node, Color branchColor, int level)
    {
        ActionNodeDisplayState displayState = _actionsMngSimulator.GetActionNodeState(node.nodeId);
        bool isSelected = node.nodeId == _actionsMngSimulator.CurrentSelectedActionNodeId;
        bool isEnabled = _actionsMngSimulator.IsActionCurrentlyEnabled(node.nodeId);
        
        // Fixed width for all cards
        const int CARD_WIDTH = 160;
        const int CARD_MIN_HEIGHT = 50;
        
        // Use cached texture for better performance
        Texture2D bgTexture = GetCachedCardTexture(branchColor, displayState);
        
        GUIStyle cardStyle = new GUIStyle(GUI.skin.box)
        {
            alignment = TextAnchor.UpperLeft,
            wordWrap = true,
            padding = new RectOffset(8, 8, 8, 8),
            margin = new RectOffset(2, 2, 2, 2),
            normal = { background = bgTexture }
        };
        
        EditorGUILayout.BeginVertical(cardStyle, GUILayout.Width(CARD_WIDTH), GUILayout.MinHeight(CARD_MIN_HEIGHT));
        
        // Action Label with state-dependent formatting (don't modify for selection)
        GUIStyle labelStyle = GetLabelStyleForState(displayState, isEnabled);
        EditorGUILayout.LabelField(node.actionLabelToExecute, labelStyle);
        
        // Instance Label (if present)
        if (!string.IsNullOrEmpty(node.instanceLabel))
        {
            GUIStyle instanceStyle = new GUIStyle(EditorStyles.miniLabel) 
            { 
                alignment = TextAnchor.UpperCenter,
                fontStyle = FontStyle.Italic,
                wordWrap = true,
                normal = { textColor = GetTextColorForState(displayState) }
            };
            EditorGUILayout.LabelField(node.instanceLabel, instanceStyle);
        }
        
        // Custom field values
        if (node.customFieldValues != null && node.customFieldValues.Any())
        {
            GUIStyle fieldsStyle = new GUIStyle(EditorStyles.miniLabel) 
            { 
                alignment = TextAnchor.UpperCenter,
                wordWrap = true,
                normal = { textColor = GetTextColorForState(displayState) }
            };
            
            List<string> fieldTexts = new List<string>();
            foreach (var kvp in node.customFieldValues)
            {
                string value = FormatCustomFieldValue(kvp.Value);
                fieldTexts.Add($"{kvp.Key}: {value}");
            }
            
            if (fieldTexts.Count > 0)
            {
                EditorGUILayout.LabelField(string.Join("\n", fieldTexts), fieldsStyle);
            }
        }
        
        EditorGUILayout.EndVertical();
        
        // Handle selection
        Rect cardRect = GUILayoutUtility.GetLastRect();
        
        // Draw border for selected item - make it more visible
        if (isSelected)
        {
            // Draw thick border around the selected card
            float borderWidth = 3f;
            Color borderColor = new Color(1f, 0.8f, 0f, 1f); // Yellow border
            
            // Top border
            EditorGUI.DrawRect(new Rect(cardRect.x - borderWidth, cardRect.y - borderWidth, cardRect.width + 2*borderWidth, borderWidth), borderColor);
            // Bottom border
            EditorGUI.DrawRect(new Rect(cardRect.x - borderWidth, cardRect.y + cardRect.height, cardRect.width + 2*borderWidth, borderWidth), borderColor);
            // Left border
            EditorGUI.DrawRect(new Rect(cardRect.x - borderWidth, cardRect.y - borderWidth, borderWidth, cardRect.height + 2*borderWidth), borderColor);
            // Right border
            EditorGUI.DrawRect(new Rect(cardRect.x + cardRect.width, cardRect.y - borderWidth, borderWidth, cardRect.height + 2*borderWidth), borderColor);
        }
        
        if (Event.current.type == EventType.MouseDown && cardRect.Contains(Event.current.mousePosition))
        {
            if (!_isObservingRuntime)
            {
                _actionsMngSimulator.SetSelectedActionNodeId(node.nodeId);
                Event.current.Use();
            }
        }
    }

    GUIStyle GetLabelStyleForState(ActionNodeDisplayState state, bool isEnabled)
    {
        GUIStyle style = new GUIStyle(EditorStyles.label)
        {
            alignment = TextAnchor.UpperCenter,
            wordWrap = true
        };

        // Set text color and font weight based on state
        Color textColor = GetTextColorForState(state);
        style.normal.textColor = textColor;
        style.hover.textColor = textColor;
        style.active.textColor = textColor;
        style.focused.textColor = textColor;

        // Bold text only for enabled actions
        if (state == ActionNodeDisplayState.Enabled || isEnabled)
        {
            style.fontStyle = FontStyle.Bold;
        }
        else
        {
            style.fontStyle = FontStyle.Normal;
        }

        return style;
    }

    Color GetTextColorForState(ActionNodeDisplayState state)
    {
        switch (state)
        {
            case ActionNodeDisplayState.Disabled:
                return Color.gray; // Grigetto per azioni disabilitate
            
            case ActionNodeDisplayState.Enabled:
            case ActionNodeDisplayState.Completed:
            default:
                return Color.white; // Bianco per tutte le altre
        }
    }

    string FormatCustomFieldValue(object value)
    {
        if (value == null) return "null";
        
        if (value is Dictionary<string, object> dict)
        {
            // Handle Vector2, Vector3, RGBA types
            if (dict.ContainsKey("x") && dict.ContainsKey("y"))
            {
                if (dict.ContainsKey("z"))
                {
                    // Vector3
                    return $"({dict["x"]}, {dict["y"]}, {dict["z"]})";
                }
                else
                {
                    // Vector2
                    return $"({dict["x"]}, {dict["y"]})";
                }
            }
            else if (dict.ContainsKey("r") && dict.ContainsKey("g") && dict.ContainsKey("b"))
            {
                // RGBA
                return $"({dict["r"]}, {dict["g"]}, {dict["b"]}, {dict.GetValueOrDefault("a", 1)})";
            }
        }
        
        if (value is bool boolVal)
        {
            return boolVal ? "true" : "false";
        }
        
        if (value is string strVal)
        {
            // Truncate long strings
            if (strVal.Length > 15)
            {
                return strVal.Substring(0, 12) + "...";
            }
            return strVal;
        }
        
        if (value is float floatVal)
        {
            return floatVal.ToString("F1");
        }
        
        string result = value.ToString();
        if (result.Length > 15)
        {
            return result.Substring(0, 12) + "...";
        }
        return result;
    }

    
    GUIStyle GetTextStyleForState(ActionNodeDisplayState state, bool isSelected) 
    {
        if (isSelected) {
            if (_actionsMngSimulator != null && _actionsMngSimulator.IsActionCurrentlyEnabled(_actionsMngSimulator.CurrentSelectedActionNodeId)) return _styleEnabledActionText;
            if (_actionsMngSimulator != null && _actionsMngSimulator.IsActionCompleted(_actionsMngSimulator.CurrentSelectedActionNodeId)) return _styleCompletedActionText;
            return _styleDisabledActionText; 
        }
        switch (state)
        {
            case ActionNodeDisplayState.Enabled:    return _styleEnabledActionText;
            case ActionNodeDisplayState.Disabled:   return _styleDisabledActionText;
            case ActionNodeDisplayState.Completed:  return _styleCompletedActionText;
            default:                                return _styleDisabledActionText; 
        }
    }

    Color GetCardBackgroundColorForState(ActionNodeDisplayState state, Color baseBranchColor, bool isSelected)
    {
        // Use the base branch color as foundation - children inherit parent's color
        Color baseColor = baseBranchColor;
        Color resultColor = baseColor;
        
        switch (state)
        {
            case ActionNodeDisplayState.Enabled:    
                // Default: use base color as is
                resultColor = baseColor;
                break;
                
            case ActionNodeDisplayState.Disabled:   
                // 50% lighter background
                resultColor = Color.Lerp(baseColor, Color.white, 0.5f);
                break;
                
            case ActionNodeDisplayState.Completed:  
                // 50% darker background
                resultColor = Color.Lerp(baseColor, Color.black, 0.5f);
                break;
                
            default:                                
                resultColor = baseColor;
                break;
        }
        
        // Selection is handled by border only - no background modification
        return resultColor;
    }
    
    Texture2D GetCachedCardTexture(Color branchColor, ActionNodeDisplayState state)
    {
        // Get the actual color for this state
        Color targetColor = GetCardBackgroundColorForState(state, branchColor, false);
        
        // Round color values to reduce cache misses
        Color cacheKey = new Color(
            Mathf.Round(branchColor.r * 10f) / 10f,
            Mathf.Round(branchColor.g * 10f) / 10f,
            Mathf.Round(branchColor.b * 10f) / 10f,
            1f
        );
        
        if (!_cardBackgroundTextures.ContainsKey(cacheKey))
        {
            _cardBackgroundTextures[cacheKey] = new Dictionary<ActionNodeDisplayState, Texture2D>();
        }
        
        if (!_cardBackgroundTextures[cacheKey].ContainsKey(state))
        {
            Texture2D tex = new Texture2D(1, 1);
            tex.SetPixel(0, 0, targetColor);
            tex.Apply();
            _cardBackgroundTextures[cacheKey][state] = tex;
        }
        
        return _cardBackgroundTextures[cacheKey][state];
    }

    void DrawActionDetailsPanel()
    {
        EditorGUILayout.LabelField("Selected Action Details:", _styleBoldLabel);
        _detailsScrollPosition = EditorGUILayout.BeginScrollView(_detailsScrollPosition, GUILayout.ExpandHeight(true));
        
        if (_actionsMngSimulator == null || string.IsNullOrEmpty(_actionsMngSimulator.CurrentSelectedActionNodeId))
        { 
            EditorGUILayout.LabelField("No action selected."); 
            EditorGUILayout.EndScrollView(); 
            return; 
        }
        
        ActionNode node = _actionsMngSimulator.GetNodeById(_actionsMngSimulator.CurrentSelectedActionNodeId);
        ActionDefinition definition = _actionsMngSimulator.GetActionDefinitionForNode(_actionsMngSimulator.CurrentSelectedActionNodeId);
        
        if (node == null) 
        { 
            EditorGUILayout.LabelField("Selected node data not found."); 
            EditorGUILayout.EndScrollView(); 
            return; 
        }
        
        // Basic Action Information (Read-only)
        EditorGUILayout.LabelField("Action Label:", EditorStyles.boldLabel);
        GUI.enabled = false;
        EditorGUILayout.TextField("", node.actionLabelToExecute);
        GUI.enabled = true;
        
        EditorGUILayout.Space(5);
        EditorGUILayout.LabelField("Node ID:", EditorStyles.boldLabel);
        GUI.enabled = false;
        EditorGUILayout.TextField("", node.nodeId);
        GUI.enabled = true;
        
        // Instance Label (Read-only)
        if (!string.IsNullOrEmpty(node.instanceLabel))
        {
            EditorGUILayout.Space(5);
            EditorGUILayout.LabelField("Instance Label:", EditorStyles.boldLabel);
            GUI.enabled = false;
            EditorGUILayout.TextField("", node.instanceLabel);
            GUI.enabled = true;
        }
        
        // Action Definition
        if (definition != null)
        {
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Action Definition:", _styleBoldLabel);
            
            EditorGUILayout.LabelField("Description:");
            GUI.enabled = false;
            EditorGUILayout.TextArea(definition.description ?? "N/A", GUI.skin.textArea, GUILayout.Height(60));
            GUI.enabled = true;
            
            if (definition.autocomplete)
            {
                EditorGUILayout.Space(5);
                EditorGUILayout.LabelField("✓ Autocomplete enabled", EditorStyles.miniLabel);
            }
            
            // Custom Fields from Definition
            if (definition.customFields != null && definition.customFields.Count > 0)
            {
                EditorGUILayout.Space(10);
                EditorGUILayout.LabelField("Available Custom Fields:", _styleBoldLabel);
                
                foreach (var field in definition.customFields)
                {
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField($"• {field.fieldName}", GUILayout.Width(120));
                    EditorGUILayout.LabelField($"({field.fieldType})", EditorStyles.miniLabel, GUILayout.Width(80));
                    if (field.defaultValue != null)
                    {
                        EditorGUILayout.LabelField($"Default: {FormatCustomFieldValue(field.defaultValue)}", EditorStyles.miniLabel);
                    }
                    EditorGUILayout.EndHorizontal();
                }
            }
        }
        else 
        { 
            EditorGUILayout.HelpBox("Action Definition not found for this ActionLabel.", MessageType.Warning); 
        }
        
        // Instance Custom Field Values
        if (node.customFieldValues != null && node.customFieldValues.Count > 0)
        {
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Instance Custom Field Values:", _styleBoldLabel);
            
            foreach (var kvp in node.customFieldValues)
            {
                EditorGUILayout.LabelField($"• {kvp.Key}:");
                
                string formattedValue = FormatDetailedCustomFieldValue(kvp.Value);
                GUI.enabled = false;
                
                // Use multiline text area for string values
                if (kvp.Value is string strValue)
                {
                    // Fixed height of 6 lines with scrolling
                    GUIStyle textAreaStyle = new GUIStyle(GUI.skin.textArea) { wordWrap = true };
                    float textHeight = EditorGUIUtility.singleLineHeight * 6f;
                    
                    Vector2 scrollPos = Vector2.zero;
                    scrollPos = EditorGUILayout.BeginScrollView(scrollPos, GUILayout.Height(textHeight));
                    EditorGUILayout.TextArea(strValue, textAreaStyle, GUILayout.ExpandHeight(true));
                    EditorGUILayout.EndScrollView();
                }
                else
                {
                    EditorGUILayout.TextField("", formattedValue);
                }
                
                GUI.enabled = true;
                EditorGUILayout.Space(5);
            }
        }
        else if (definition?.customFields?.Count > 0)
        {
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Instance Custom Field Values:", _styleBoldLabel);
            EditorGUILayout.LabelField("(Using default values)", EditorStyles.miniLabel);
        }
        
        // State Information
        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("Current State:", _styleBoldLabel);
        
        ActionNodeDisplayState displayState = _actionsMngSimulator.GetActionNodeState(node.nodeId);
        EditorGUILayout.LabelField($"Status: {displayState}");
        
        bool isEnabled = _actionsMngSimulator.IsActionCurrentlyEnabled(node.nodeId);
        bool isCompleted = _actionsMngSimulator.IsActionCompleted(node.nodeId);
        
        EditorGUILayout.LabelField($"Enabled: {(isEnabled ? "Yes" : "No")}");
        EditorGUILayout.LabelField($"Completed: {(isCompleted ? "Yes" : "No")}");
        
        EditorGUILayout.EndScrollView();
    }
    
    string FormatDetailedCustomFieldValue(object value)
    {
        if (value == null) return "null";
        
        if (value is Dictionary<string, object> dict)
        {
            // Handle Vector2, Vector3, RGBA types with full precision
            if (dict.ContainsKey("x") && dict.ContainsKey("y"))
            {
                if (dict.ContainsKey("z"))
                {
                    // Vector3
                    return $"({dict["x"]}, {dict["y"]}, {dict["z"]})";
                }
                else
                {
                    // Vector2
                    return $"({dict["x"]}, {dict["y"]})";
                }
            }
            else if (dict.ContainsKey("r") && dict.ContainsKey("g") && dict.ContainsKey("b"))
            {
                // RGBA
                return $"({dict["r"]}, {dict["g"]}, {dict["b"]}, {dict.GetValueOrDefault("a", 1)})";
            }
            else
            {
                // Generic dictionary
                var items = dict.Select(kv => $"{kv.Key}: {FormatDetailedCustomFieldValue(kv.Value)}");
                return $"{{ {string.Join(", ", items)} }}";
            }
        }
        
        if (value is bool boolVal)
        {
            return boolVal ? "true" : "false";
        }
        
        return value.ToString();
    }
    
    private string FormatPropertyValue(object propValue)
    {
        if (propValue == null) return "null";
        if (propValue is Newtonsoft.Json.Linq.JObject jObj) return "{ " + string.Join(", ", jObj.Properties().Select(p => $"{p.Name}:{FormatPropertyValue(p.Value)}")) + " }";
        if (propValue is Newtonsoft.Json.Linq.JValue jVal) return jVal.Value?.ToString() ?? "null";
        if (propValue is Newtonsoft.Json.Linq.JArray jArray) return "[ " + string.Join(", ", jArray.Select(FormatPropertyValue)) + " ]";
        if (propValue is Dictionary<string, object> dict) return "{ " + string.Join(", ", dict.Select(kv => $"{kv.Key}:{FormatPropertyValue(kv.Value)}")) + " }";
        if (propValue is List<object> listObj) return "[ " + string.Join(", ", listObj.Select(FormatPropertyValue)) + " ]";
        if (propValue is System.Collections.IEnumerable enumVal && !(propValue is string)) {
            List<string> sList = new List<string>();
            foreach(var item in enumVal) sList.Add(FormatPropertyValue(item));
            return "[ " + string.Join(", ", sList) + " ]";
        }
        return propValue.ToString();
    }

    void DrawConsolePanel()
    {
        EditorGUILayout.LabelField("Simulator Log:", _styleBoldLabel);
        _consoleScrollPosition = EditorGUILayout.BeginScrollView(_consoleScrollPosition, GUI.skin.box, GUILayout.MinHeight(70), GUILayout.MaxHeight(120), GUILayout.ExpandHeight(false));
        EditorGUILayout.TextArea(_consoleText, _styleConsoleTextArea, GUILayout.ExpandHeight(true));
        EditorGUILayout.EndScrollView();
        if (GUILayout.Button("Clear Log", GUILayout.Width(90))) { _consoleText = ""; LogToConsole("Log cleared.", false); }
    }

    private void LogToConsole(string message, bool includeTimestamp = true)
    {
        string entry = "";
        if(includeTimestamp) entry += $"[{System.DateTime.Now.ToString("HH:mm:ss")}] ";
        entry += message + "\n";
        if(_consoleText.Length + entry.Length > 12000) { _consoleText = _consoleText.Substring(Mathf.Max(0, _consoleText.Length - 11000)); }
        _consoleText += entry;
        if (this != null) { _consoleScrollPosition.y = Mathf.Infinity; Repaint(); }
    }
}