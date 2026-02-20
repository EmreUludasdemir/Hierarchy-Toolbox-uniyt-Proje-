// FILE: Assets/YourPublisher/HierarchyToolbox/Editor/Tabs/RenameTab.cs
using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace YourPublisher.HierarchyToolbox
{
    /// <summary>
    /// Tab for renaming GameObjects with various patterns and options.
    /// Supports prefix, suffix, numbering, find/replace, and ordering modes.
    /// </summary>
    public sealed class RenameTab
    {
        private enum OrderMode
        {
            SiblingOrder = 0,
            SelectionOrder = 1
        }

        // UI State - cached to avoid allocations
        private Vector2 _scrollPosition;
        private string _prefix = string.Empty;
        private string _suffix = string.Empty;
        private string _baseName = string.Empty;
        private bool _useNumbering = true;
        private int _startIndex = 1;
        private int _padding = 2;
        private string _findText = string.Empty;
        private string _replaceText = string.Empty;
        private OrderMode _orderMode = OrderMode.SiblingOrder;

        // Status feedback
        private string _lastStatusMessage = string.Empty;
        private MessageType _lastStatusType = MessageType.None;
        private double _statusClearTime;

        // Reusable collections to avoid allocations
        private readonly List<GameObject> _sortedObjects = new List<GameObject>(64);
        private readonly StringBuilder _nameBuilder = new StringBuilder(256);

        // Cached padding format strings (D1 through D9)
        private static readonly string[] PaddingFormats = { "D1", "D2", "D3", "D4", "D5", "D6", "D7", "D8", "D9" };

        public void OnGUI(SelectionInfo selectionInfo)
        {
            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);

            EditorGUILayout.LabelField("Rename", EditorStyles.boldLabel);
            EditorGUILayout.Space(4);

            if (!selectionInfo.HasSelection)
            {
                EditorGUILayout.HelpBox(
                    "Select one or more GameObjects in the Hierarchy to rename.",
                    MessageType.Warning);
                EditorGUILayout.EndScrollView();
                return;
            }

            DrawBaseNameSection();
            EditorGUILayout.Space(4);

            DrawPrefixSuffixSection();
            EditorGUILayout.Space(4);

            DrawNumberingSection();
            EditorGUILayout.Space(4);

            DrawFindReplaceSection();
            EditorGUILayout.Space(4);

            DrawOrderModeSection();
            EditorGUILayout.Space(8);

            DrawActionButtons(selectionInfo);

            DrawStatusMessage();

            EditorGUILayout.EndScrollView();
        }

        private void DrawBaseNameSection()
        {
            EditorGUILayout.LabelField("Base Name", EditorStyles.miniBoldLabel);
            
            _baseName = EditorGUILayout.TextField("New Name", _baseName);
            
            EditorGUILayout.HelpBox(
                "Leave empty to keep original names. If set, all selected objects will be renamed to this base name.",
                MessageType.None);
        }

        private void DrawPrefixSuffixSection()
        {
            EditorGUILayout.LabelField("Prefix / Suffix", EditorStyles.miniBoldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Prefix");
                _prefix = EditorGUILayout.TextField(_prefix);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Suffix");
                _suffix = EditorGUILayout.TextField(_suffix);
            }
        }

        private void DrawNumberingSection()
        {
            EditorGUILayout.LabelField("Numbering", EditorStyles.miniBoldLabel);

            _useNumbering = EditorGUILayout.Toggle("Add Numbers", _useNumbering);

            using (new EditorGUI.DisabledScope(!_useNumbering))
            {
                _startIndex = EditorGUILayout.IntField("Start Index", _startIndex);
                _startIndex = Mathf.Max(0, _startIndex);

                _padding = EditorGUILayout.IntSlider("Padding (Digits)", _padding, 1, 9);

                // Preview
                string paddingFormat = GetPaddingFormat(_padding);
                string preview = _startIndex.ToString(paddingFormat);
                EditorGUILayout.LabelField("Preview:", preview, EditorStyles.miniLabel);
            }
        }

        private void DrawFindReplaceSection()
        {
            EditorGUILayout.LabelField("Find & Replace", EditorStyles.miniBoldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Find");
                _findText = EditorGUILayout.TextField(_findText);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Replace");
                _replaceText = EditorGUILayout.TextField(_replaceText);
            }
        }

        private void DrawOrderModeSection()
        {
            EditorGUILayout.LabelField("Ordering", EditorStyles.miniBoldLabel);

            _orderMode = (OrderMode)EditorGUILayout.EnumPopup("Number Order", _orderMode);

            string orderHelp = _orderMode == OrderMode.SiblingOrder
                ? "Objects are numbered by their sibling index in the hierarchy."
                : "Objects are numbered in the order they were selected.";
            
            EditorGUILayout.HelpBox(orderHelp, MessageType.None);
        }

        private void DrawActionButtons(SelectionInfo selectionInfo)
        {
            EditorGUILayout.LabelField($"Will rename {selectionInfo.GameObjectCount} object(s)", EditorStyles.centeredGreyMiniLabel);

            EditorGUILayout.Space(4);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Apply Rename", GUILayout.Height(28)))
                {
                    ApplyRename(selectionInfo);
                }

                if (GUILayout.Button("Reset Fields", GUILayout.Height(28), GUILayout.Width(100)))
                {
                    ResetFields();
                }
            }

            EditorGUILayout.Space(4);

            // Separate Find & Replace button
            bool hasFindText = !string.IsNullOrEmpty(_findText);
            using (new EditorGUI.DisabledScope(!hasFindText))
            {
                if (GUILayout.Button("Apply Find & Replace Only", GUILayout.Height(24)))
                {
                    ApplyFindReplace(selectionInfo);
                }
            }
        }

        private void DrawStatusMessage()
        {
            // Clear status after timeout
            if (_lastStatusType != MessageType.None && EditorApplication.timeSinceStartup > _statusClearTime)
            {
                _lastStatusMessage = string.Empty;
                _lastStatusType = MessageType.None;
            }

            if (_lastStatusType != MessageType.None && !string.IsNullOrEmpty(_lastStatusMessage))
            {
                EditorGUILayout.Space(4);
                EditorGUILayout.HelpBox(_lastStatusMessage, _lastStatusType);
            }
        }

        private void ApplyRename(SelectionInfo selectionInfo)
        {
            if (!selectionInfo.HasSelection)
            {
                SetStatus("No objects selected.", MessageType.Warning);
                return;
            }

            // Get sorted objects based on order mode
            GetSortedObjects(selectionInfo, _sortedObjects);

            if (_sortedObjects.Count == 0)
            {
                SetStatus("No valid objects to rename.", MessageType.Warning);
                return;
            }

            // Record undo for all objects
            GameObject[] objectsArray = _sortedObjects.ToArray();
            Undo.RecordObjects(objectsArray, "Rename GameObjects");

            int renamedCount = 0;
            string paddingFormat = GetPaddingFormat(_padding);

            for (int i = 0; i < _sortedObjects.Count; i++)
            {
                GameObject go = _sortedObjects[i];
                if (go == null) continue;

                string newName = BuildNewName(go.name, i, paddingFormat);

                if (!string.IsNullOrEmpty(newName) && newName != go.name)
                {
                    go.name = newName;
                    EditorUtility.SetDirty(go);
                    renamedCount++;
                }
            }

            if (renamedCount > 0)
            {
                SetStatus($"Renamed {renamedCount} object(s). Press Ctrl+Z to undo.", MessageType.Info);
            }
            else
            {
                SetStatus("No changes were made.", MessageType.Info);
            }

            _sortedObjects.Clear();
        }

        private void ApplyFindReplace(SelectionInfo selectionInfo)
        {
            if (!selectionInfo.HasSelection)
            {
                SetStatus("No objects selected.", MessageType.Warning);
                return;
            }

            if (string.IsNullOrEmpty(_findText))
            {
                SetStatus("Find text is empty.", MessageType.Warning);
                return;
            }

            GameObject[] objects = selectionInfo.GameObjects;
            
            // Record undo
            Undo.RecordObjects(objects, "Find & Replace in Names");

            int replacedCount = 0;

            for (int i = 0; i < objects.Length; i++)
            {
                GameObject go = objects[i];
                if (go == null) continue;

                string originalName = go.name;
                
                if (originalName.Contains(_findText))
                {
                    string newName = originalName.Replace(_findText, _replaceText ?? string.Empty);
                    
                    // Prevent empty names
                    if (!string.IsNullOrEmpty(newName))
                    {
                        go.name = newName;
                        EditorUtility.SetDirty(go);
                        replacedCount++;
                    }
                }
            }

            if (replacedCount > 0)
            {
                SetStatus($"Replaced in {replacedCount} object(s). Press Ctrl+Z to undo.", MessageType.Info);
            }
            else
            {
                SetStatus($"No occurrences of \"{_findText}\" found.", MessageType.Info);
            }
        }

        private string BuildNewName(string originalName, int index, string paddingFormat)
        {
            _nameBuilder.Clear();

            // Prefix
            if (!string.IsNullOrEmpty(_prefix))
            {
                _nameBuilder.Append(_prefix);
            }

            // Base name or original name
            if (!string.IsNullOrEmpty(_baseName))
            {
                _nameBuilder.Append(_baseName);
            }
            else
            {
                _nameBuilder.Append(originalName);
            }

            // Numbering
            if (_useNumbering)
            {
                _nameBuilder.Append("_");
                _nameBuilder.Append((_startIndex + index).ToString(paddingFormat));
            }

            // Suffix
            if (!string.IsNullOrEmpty(_suffix))
            {
                _nameBuilder.Append(_suffix);
            }

            string result = _nameBuilder.ToString();

            // Apply find/replace if set
            if (!string.IsNullOrEmpty(_findText) && result.Contains(_findText))
            {
                result = result.Replace(_findText, _replaceText ?? string.Empty);
            }

            // Ensure name is never empty
            if (string.IsNullOrEmpty(result))
            {
                result = originalName;
            }

            return result;
        }

        private void GetSortedObjects(SelectionInfo selectionInfo, List<GameObject> output)
        {
            output.Clear();

            GameObject[] objects = selectionInfo.GameObjects;
            if (objects == null || objects.Length == 0) return;

            // Add all non-null objects
            for (int i = 0; i < objects.Length; i++)
            {
                if (objects[i] != null)
                {
                    output.Add(objects[i]);
                }
            }

            if (output.Count == 0) return;

            // Sort based on mode
            if (_orderMode == OrderMode.SiblingOrder)
            {
                // Sort by hierarchy depth first, then sibling index
                output.Sort(CompareBySiblingOrder);
            }
            // SelectionOrder: keep original order from Selection.gameObjects
        }

        private static int CompareBySiblingOrder(GameObject a, GameObject b)
        {
            if (a == null && b == null) return 0;
            if (a == null) return 1;
            if (b == null) return -1;

            // Get hierarchy depth
            int depthA = GetHierarchyDepth(a.transform);
            int depthB = GetHierarchyDepth(b.transform);

            // First sort by parent (group siblings together)
            Transform parentA = a.transform.parent;
            Transform parentB = b.transform.parent;

            if (parentA != parentB)
            {
                // Different parents - sort by depth, then by parent instance ID
                if (depthA != depthB)
                    return depthA.CompareTo(depthB);

                int parentIdA = parentA != null ? parentA.GetInstanceID() : 0;
                int parentIdB = parentB != null ? parentB.GetInstanceID() : 0;
                return parentIdA.CompareTo(parentIdB);
            }

            // Same parent - sort by sibling index
            return a.transform.GetSiblingIndex().CompareTo(b.transform.GetSiblingIndex());
        }

        private static int GetHierarchyDepth(Transform t)
        {
            int depth = 0;
            while (t.parent != null)
            {
                depth++;
                t = t.parent;
            }
            return depth;
        }

        private static string GetPaddingFormat(int digits)
        {
            int index = Mathf.Clamp(digits - 1, 0, PaddingFormats.Length - 1);
            return PaddingFormats[index];
        }

        private void SetStatus(string message, MessageType type)
        {
            _lastStatusMessage = message;
            _lastStatusType = type;
            _statusClearTime = EditorApplication.timeSinceStartup + 5.0; // Clear after 5 seconds
        }

        private void ResetFields()
        {
            _prefix = string.Empty;
            _suffix = string.Empty;
            _baseName = string.Empty;
            _useNumbering = true;
            _startIndex = 1;
            _padding = 2;
            _findText = string.Empty;
            _replaceText = string.Empty;
            _orderMode = OrderMode.SiblingOrder;
            _lastStatusMessage = string.Empty;
            _lastStatusType = MessageType.None;

            GUI.FocusControl(null);
        }
    }
}
