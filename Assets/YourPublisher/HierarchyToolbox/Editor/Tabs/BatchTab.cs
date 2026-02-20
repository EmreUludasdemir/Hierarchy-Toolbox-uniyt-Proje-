// FILE: Assets/YourPublisher/HierarchyToolbox/Editor/Tabs/BatchTab.cs
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace YourPublisher.HierarchyToolbox
{
    /// <summary>
    /// Tab for batch operations on selected GameObjects.
    /// Supports tag, layer, static flags, and recursive application.
    /// </summary>
    public sealed class BatchTab
    {
        private Vector2 _scrollPosition;

        private bool _includeChildren = true;
        private bool _applyTag;
        private bool _applyLayer;
        private bool _applyStaticFlags;

        private string _targetTag = "Untagged";
        private int _targetLayer;
        private StaticEditorFlags _targetStaticFlags = StaticEditorFlags.None;

        private readonly List<GameObject> _targets = new List<GameObject>(128);
        private readonly HashSet<int> _targetIds = new HashSet<int>();

        private string _statusMessage = string.Empty;
        private MessageType _statusType = MessageType.None;
        private double _statusClearTime;

        public void OnGUI(SelectionInfo selectionInfo)
        {
            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);

            EditorGUILayout.LabelField("Batch Operations", EditorStyles.boldLabel);
            EditorGUILayout.Space(4);

            if (!selectionInfo.HasSelection)
            {
                EditorGUILayout.HelpBox(
                    "Select one or more GameObjects for batch operations.",
                    MessageType.Warning);
            }

            DrawTargetOptions();
            EditorGUILayout.Space(6);
            DrawOperationOptions();
            EditorGUILayout.Space(10);
            DrawActionButtons(selectionInfo);
            DrawStatusMessage();

            EditorGUILayout.EndScrollView();
        }

        private void DrawTargetOptions()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Target", EditorStyles.miniBoldLabel);
                _includeChildren = EditorGUILayout.ToggleLeft("Include children", _includeChildren);
            }
        }

        private void DrawOperationOptions()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Operations", EditorStyles.miniBoldLabel);

                _applyTag = EditorGUILayout.ToggleLeft("Set Tag", _applyTag);
                using (new EditorGUI.DisabledScope(!_applyTag))
                {
                    _targetTag = EditorGUILayout.TagField("Tag", _targetTag);
                }

                EditorGUILayout.Space(2);

                _applyLayer = EditorGUILayout.ToggleLeft("Set Layer", _applyLayer);
                using (new EditorGUI.DisabledScope(!_applyLayer))
                {
                    _targetLayer = EditorGUILayout.LayerField("Layer", _targetLayer);
                }

                EditorGUILayout.Space(2);

                _applyStaticFlags = EditorGUILayout.ToggleLeft("Set Static Flags", _applyStaticFlags);
                using (new EditorGUI.DisabledScope(!_applyStaticFlags))
                {
                    _targetStaticFlags = (StaticEditorFlags)EditorGUILayout.EnumFlagsField(
                        "Static Flags",
                        _targetStaticFlags);
                }
            }
        }

        private void DrawActionButtons(SelectionInfo selectionInfo)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!selectionInfo.HasSelection))
                {
                    if (GUILayout.Button("Apply Batch Operation", GUILayout.Height(28)))
                    {
                        ApplyBatchOperations(selectionInfo);
                    }
                }

                if (GUILayout.Button("Reset", GUILayout.Height(28), GUILayout.Width(90)))
                {
                    ResetFields();
                }
            }
        }

        private void ApplyBatchOperations(SelectionInfo selectionInfo)
        {
            if (!selectionInfo.HasSelection)
            {
                SetStatus("No objects selected.", MessageType.Warning);
                return;
            }

            if (!_applyTag && !_applyLayer && !_applyStaticFlags)
            {
                SetStatus("Enable at least one batch operation.", MessageType.Warning);
                return;
            }

            CollectTargets(selectionInfo, _targets);
            if (_targets.Count == 0)
            {
                SetStatus("No valid objects to process.", MessageType.Warning);
                return;
            }

            Undo.SetCurrentGroupName("Batch Update GameObjects");
            int undoGroup = Undo.GetCurrentGroup();
            Undo.RecordObjects(_targets.ToArray(), "Batch Update GameObjects");

            int changedObjects = 0;

            for (int i = 0; i < _targets.Count; i++)
            {
                GameObject go = _targets[i];
                if (go == null) continue;

                bool changed = false;

                if (_applyTag && go.tag != _targetTag)
                {
                    go.tag = _targetTag;
                    changed = true;
                }

                if (_applyLayer && go.layer != _targetLayer)
                {
                    go.layer = _targetLayer;
                    changed = true;
                }

                if (_applyStaticFlags)
                {
                    StaticEditorFlags currentFlags = GameObjectUtility.GetStaticEditorFlags(go);
                    if (currentFlags != _targetStaticFlags)
                    {
                        GameObjectUtility.SetStaticEditorFlags(go, _targetStaticFlags);
                        changed = true;
                    }
                }

                if (changed)
                {
                    EditorUtility.SetDirty(go);
                    changedObjects++;
                }
            }

            Undo.CollapseUndoOperations(undoGroup);

            if (changedObjects > 0)
            {
                SetStatus(
                    $"Updated {changedObjects} object(s). Press Ctrl+Z to undo.",
                    MessageType.Info);
            }
            else
            {
                SetStatus("No changes were required.", MessageType.Info);
            }
        }

        private void CollectTargets(SelectionInfo selectionInfo, List<GameObject> output)
        {
            output.Clear();
            _targetIds.Clear();

            GameObject[] roots = selectionInfo.GameObjects;
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject root = roots[i];
                if (root == null) continue;

                if (_includeChildren)
                {
                    AddRecursive(root, output);
                }
                else
                {
                    AddUnique(root, output);
                }
            }
        }

        private void AddRecursive(GameObject root, List<GameObject> output)
        {
            AddUnique(root, output);

            Transform transform = root.transform;
            for (int i = 0; i < transform.childCount; i++)
            {
                AddRecursive(transform.GetChild(i).gameObject, output);
            }
        }

        private void AddUnique(GameObject go, List<GameObject> output)
        {
            if (go == null) return;

            int id = go.GetInstanceID();
            if (_targetIds.Add(id))
            {
                output.Add(go);
            }
        }

        private void ResetFields()
        {
            _includeChildren = true;
            _applyTag = false;
            _applyLayer = false;
            _applyStaticFlags = false;
            _targetTag = "Untagged";
            _targetLayer = 0;
            _targetStaticFlags = StaticEditorFlags.None;
            _statusMessage = string.Empty;
            _statusType = MessageType.None;
        }

        private void DrawStatusMessage()
        {
            if (_statusType != MessageType.None && EditorApplication.timeSinceStartup > _statusClearTime)
            {
                _statusType = MessageType.None;
                _statusMessage = string.Empty;
            }

            if (_statusType != MessageType.None && !string.IsNullOrEmpty(_statusMessage))
            {
                EditorGUILayout.Space(6);
                EditorGUILayout.HelpBox(_statusMessage, _statusType);
            }
        }

        private void SetStatus(string message, MessageType type)
        {
            _statusMessage = message;
            _statusType = type;
            _statusClearTime = EditorApplication.timeSinceStartup + 5.5;
        }
    }
}
