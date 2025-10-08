// This class is a non-MonoBehaviour wrapper around SessionLogicCore for the Editor Simulator.

using System;
using System.Collections.Generic;
using System.Linq;
using SessionFramework.DataModels;
using UnityEngine; 

namespace SessionFramework.Core
{
    public class ActionsMngSimulator
    {
        private SessionLogicCore _logicCore;
        private HashSet<string> _autocompletedNodeIds = new HashSet<string>();
        private HashSet<string> _previousActiveNodeIds = new HashSet<string>();

        public SessionActionsGraph CurrentSessionGraph => _logicCore?.CurrentSessionGraph;
        public ProjectData FullProjectData => _logicCore?.FullProjectData; 
        public int CurrentStepIndex => _logicCore?.CurrentStepIndex ?? -1;
        public string CurrentSelectedActionNodeId => _logicCore?.CurrentSelectedActionNodeId;
        public List<string> ActionExecutionPath => _logicCore?.ActionExecutionPath ?? new List<string>();


        public event Action OnSimulationStateChanged;
        public event Action<string> OnActionStatusLog;

        public ActionsMngSimulator(ProjectData projectData)
        {
            if (projectData == null) {
                Debug.LogError("ActionsMngSimulator: ProjectData cannot be null during construction.");
                return;
            }
            _logicCore = new SessionLogicCore(projectData);
            if (_logicCore != null)
            {
                _logicCore.OnCoreStateChanged += HandleCoreStateChanged;
                _logicCore.OnCoreLog += HandleCoreLog;
            }
        }

        private void HandleCoreStateChanged()
        {
            CheckForAutoCompleteActions();
            OnSimulationStateChanged?.Invoke();
        }

        private void HandleCoreLog(string message)
        {
            OnActionStatusLog?.Invoke(message);
        }

        public bool LoadSession(string sessionName)
        {
            _autocompletedNodeIds.Clear();
            _previousActiveNodeIds.Clear();
            return _logicCore?.LoadSession(sessionName) ?? false;
        }

        public void RestartSimulation()
        {
            _autocompletedNodeIds.Clear();
            _previousActiveNodeIds.Clear();
            _logicCore?.RestartSimulation();
        }

        public ActionNode GetNodeById(string nodeId)
        {
            return _logicCore?.GetNodeById(nodeId);
        }

        public ActionDefinition GetActionDefinitionForNode(string nodeId)
        {
            return _logicCore?.GetActionDefinitionForNode(nodeId);
        }

        public void SetSelectedActionNodeId(string nodeId) 
        {
            _logicCore?.SetSelectedActionNodeId(nodeId);
        }
        
        public bool SimulateCompleteSelectedAction()
        {
            if (_logicCore == null || string.IsNullOrEmpty(_logicCore.CurrentSelectedActionNodeId))
            {
                OnActionStatusLog?.Invoke("Simulate Error: No action selected in simulator logic core.");
                return false;
            }
            return _logicCore.CompleteAction(_logicCore.CurrentSelectedActionNodeId);
        }

        public bool IsActionCurrentlyEnabled(string nodeId)
        {
            return _logicCore?.IsActionCurrentlyEnabled(nodeId) ?? false;
        }

        public bool IsActionCompleted(string nodeId)
        {
            return _logicCore?.IsActionCompleted(nodeId) ?? false;
        }
        
        public bool IsCurrentStepCompleted()
        {
            return _logicCore?.IsCurrentStepCompleted() ?? true; 
        }

        public ActionNodeDisplayState GetActionNodeState(string nodeId)
        {
            return _logicCore?.GetActionNodeState(nodeId) ?? ActionNodeDisplayState.Disabled; 
        }

        public float GetCompletionPercentage()
        {
            return _logicCore?.GetCompletionPercentage() ?? 0f;
        }

        public void SimulateCompleteCurrentStep()
        {
            _logicCore?.SimulateCompleteCurrentStep();
        }

        /// <summary>
        /// Forces the simulator's internal logic core to match the provided runtime state.
        /// </summary>
        public void ForceSyncState(int runtimeStepIndex, List<string> runtimeActiveIds, List<string> runtimeDisabledIds, List<string> runtimeCompletedIds, List<string> runtimeScopeStack)
        {
            if (_logicCore == null) 
            {
                OnActionStatusLog?.Invoke("ForceSyncState Error: LogicCore is null.");
                return;
            }
            // Call the public method on SessionLogicCore to update its state
            _logicCore.ForceSyncState(runtimeStepIndex, runtimeActiveIds, runtimeDisabledIds, runtimeCompletedIds, runtimeScopeStack);
            
            // Update our tracking to prevent auto-completing actions that were already handled by runtime
            _previousActiveNodeIds = new HashSet<string>(runtimeActiveIds ?? new List<string>());
            // Also mark completed actions as autocompleted to avoid re-processing
            if (runtimeCompletedIds != null)
            {
                foreach (var completedId in runtimeCompletedIds)
                {
                    _autocompletedNodeIds.Add(completedId);
                }
            }
            
            OnActionStatusLog?.Invoke($"Simulator state force-synced with runtime: Step {runtimeStepIndex}.");
            // OnSimulationStateChanged will be invoked by _logicCore.OnCoreStateChanged if the state actually changed
        }

        private void CheckForAutoCompleteActions()
        {
            if (_logicCore == null) return;

            var currentActiveNodeIds = new HashSet<string>(_logicCore.ActiveActionNodeIds);
            
            // Find newly activated nodes that weren't active before
            foreach (var nodeId in currentActiveNodeIds)
            {
                if (!_previousActiveNodeIds.Contains(nodeId) && !_autocompletedNodeIds.Contains(nodeId))
                {
                    if (ShouldAutoComplete(nodeId))
                    {
                        _autocompletedNodeIds.Add(nodeId);
                        OnActionStatusLog?.Invoke($"[Simulator] Auto-completing action node {nodeId.Substring(0, Math.Min(8, nodeId.Length))} - autocomplete flag is true");
                        
                        // Complete immediately in simulation mode (no runtime effects to worry about)
                        _logicCore.CompleteAction(nodeId);
                    }
                }
            }

            // Update the tracking set for next time
            _previousActiveNodeIds = currentActiveNodeIds;
            
            // Clean up completed nodes from tracking
            _autocompletedNodeIds.RemoveWhere(nodeId => !currentActiveNodeIds.Contains(nodeId));
        }

        private bool ShouldAutoComplete(string nodeId)
        {
            if (_logicCore == null) return false;
            
            ActionNode node = _logicCore.GetNodeById(nodeId);
            if (node == null) return false;
            
            ActionDefinition actionDef = _logicCore.GetActionDefinitionForNode(nodeId);
            return actionDef != null && actionDef.autocomplete;
        }
    }
}