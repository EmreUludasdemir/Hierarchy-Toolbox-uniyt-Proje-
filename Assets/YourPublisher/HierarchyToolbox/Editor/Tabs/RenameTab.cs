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
    /// Supports prefix, suffix, numbering, find/replace, ordering, and preview.
    /// </summary>
    public sealed class RenameTab
    {
        private enum OrderMode
        {
            SiblingOrder = 0,
            SelectionOrder = 1
        }

        private struct RenamePreviewItem
        {
            public GameObject GameObject;
            public string CurrentName;
            public string ProposedName;
            public bool WillChange;
            public bool HasConflict;
        }

        // UI state
        private Vector2 _scrollPosition;
        private Vector2 _previewScrollPosition;
        private string _prefix = string.Empty;
        private string _suffix = string.Empty;
        private string _baseName = string.Empty;
        private bool _useNumbering = true;
        private int _startIndex = 1;
        private int _padding = 2;
        private string _findText = string.Empty;
        private string _replaceText = string.Empty;
        private OrderMode _orderMode = OrderMode.SiblingOrder;
        private bool _showPreview = true;
        private bool _hideUnchangedPreview;
        private bool _blockOnConflicts = true;

        // Status feedback
        private string _lastStatusMessage = string.Empty;
        private MessageType _lastStatusType = MessageType.None;
        private double _statusClearTime;

        // Preview state
        private int _previewChangeCount;
        private int _previewConflictCount;

        // Reusable collections
        private readonly List<GameObject> _sortedObjects = new List<GameObject>(64);
        private readonly List<RenamePreviewItem> _previewItems = new List<RenamePreviewItem>(64);
        private readonly Dictionary<int, string> _predictedNameById = new Dictionary<int, string>(64);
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
            EditorGUILayout.Space(6);

            RebuildPreview(selectionInfo);
            DrawPreviewSection();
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
                "Leave empty to keep original names. If set, all selected objects will use this base name.",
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
                ? "Objects are numbered by sibling order in hierarchy."
                : "Objects are numbered in selection order.";

            EditorGUILayout.HelpBox(orderHelp, MessageType.None);
        }

        private void DrawPreviewSection()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                _showPreview = EditorGUILayout.Foldout(_showPreview, "Rename Preview", true);

                EditorGUILayout.LabelField(
                    $"Planned changes: {_previewChangeCount}/{_previewItems.Count}",
                    EditorStyles.miniLabel);

                _hideUnchangedPreview = EditorGUILayout.ToggleLeft("Hide unchanged rows", _hideUnchangedPreview);
                _blockOnConflicts = EditorGUILayout.ToggleLeft("Block apply when conflicts exist", _blockOnConflicts);

                if (_previewConflictCount > 0)
                {
                    EditorGUILayout.HelpBox(
                        $"{_previewConflictCount} conflict(s) detected. Some names would collide under the same parent.",
                        MessageType.Warning);
                }

                if (!_showPreview)
                {
                    return;
                }

                if (_previewItems.Count == 0)
                {
                    EditorGUILayout.LabelField("No preview items.", EditorStyles.miniLabel);
                    return;
                }

                _previewScrollPosition = EditorGUILayout.BeginScrollView(
                    _previewScrollPosition,
                    GUILayout.MaxHeight(200));

                int shownRows = 0;

                for (int i = 0; i < _previewItems.Count; i++)
                {
                    RenamePreviewItem item = _previewItems[i];

                    if (_hideUnchangedPreview && !item.WillChange)
                    {
                        continue;
                    }

                    shownRows++;

                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.ObjectField(item.GameObject, typeof(GameObject), true, GUILayout.Width(170));
                        EditorGUILayout.LabelField(item.CurrentName, EditorStyles.miniLabel, GUILayout.Width(120));
                        EditorGUILayout.LabelField("->", EditorStyles.miniLabel, GUILayout.Width(14));
                        EditorGUILayout.LabelField(item.ProposedName, EditorStyles.label);

                        if (item.HasConflict)
                        {
                            EditorGUILayout.LabelField("Conflict", EditorStyles.boldLabel, GUILayout.Width(60));
                        }
                        else if (!item.WillChange)
                        {
                            EditorGUILayout.LabelField("Same", EditorStyles.centeredGreyMiniLabel, GUILayout.Width(60));
                        }
                    }
                }

                if (shownRows == 0)
                {
                    EditorGUILayout.LabelField("All rows are unchanged.", EditorStyles.miniLabel);
                }

                EditorGUILayout.EndScrollView();
            }
        }

        private void DrawActionButtons(SelectionInfo selectionInfo)
        {
            EditorGUILayout.LabelField(
                $"Will rename {_previewChangeCount} object(s)",
                EditorStyles.centeredGreyMiniLabel);

            EditorGUILayout.Space(4);

            bool blockApply = _blockOnConflicts && _previewConflictCount > 0;

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(blockApply))
                {
                    if (GUILayout.Button("Apply Rename", GUILayout.Height(28)))
                    {
                        ApplyRename(selectionInfo);
                    }
                }

                if (GUILayout.Button("Reset Fields", GUILayout.Height(28), GUILayout.Width(100)))
                {
                    ResetFields();
                }
            }

            if (blockApply)
            {
                EditorGUILayout.HelpBox(
                    "Apply Rename is blocked because conflict detection is enabled.",
                    MessageType.Warning);
            }

            EditorGUILayout.Space(4);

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

        private void RebuildPreview(SelectionInfo selectionInfo)
        {
            _previewItems.Clear();
            _predictedNameById.Clear();
            _previewChangeCount = 0;
            _previewConflictCount = 0;

            if (!selectionInfo.HasSelection)
            {
                return;
            }

            GetSortedObjects(selectionInfo, _sortedObjects);
            if (_sortedObjects.Count == 0)
            {
                return;
            }

            string paddingFormat = GetPaddingFormat(_padding);

            for (int i = 0; i < _sortedObjects.Count; i++)
            {
                GameObject go = _sortedObjects[i];
                if (go == null) continue;

                string currentName = go.name;
                string proposedName = BuildNewName(currentName, i, paddingFormat);
                bool willChange = !string.Equals(currentName, proposedName, StringComparison.Ordinal);

                if (willChange)
                {
                    _previewChangeCount++;
                }

                _previewItems.Add(new RenamePreviewItem
                {
                    GameObject = go,
                    CurrentName = currentName,
                    ProposedName = proposedName,
                    WillChange = willChange,
                    HasConflict = false
                });

                _predictedNameById[go.GetInstanceID()] = proposedName;
            }

            for (int i = 0; i < _previewItems.Count; i++)
            {
                RenamePreviewItem item = _previewItems[i];
                if (!item.WillChange || item.GameObject == null)
                {
                    continue;
                }

                if (WouldConflictUnderParent(item.GameObject, item.ProposedName))
                {
                    item.HasConflict = true;
                    _previewItems[i] = item;
                    _previewConflictCount++;
                }
            }

            _sortedObjects.Clear();
        }

        private bool WouldConflictUnderParent(GameObject source, string proposedName)
        {
            if (source == null || string.IsNullOrEmpty(proposedName))
            {
                return false;
            }

            Transform parent = source.transform.parent;
            if (parent != null)
            {
                for (int i = 0; i < parent.childCount; i++)
                {
                    GameObject sibling = parent.GetChild(i).gameObject;
                    if (sibling == source)
                    {
                        continue;
                    }

                    string siblingResultName = GetPredictedOrCurrentName(sibling);
                    if (string.Equals(siblingResultName, proposedName, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }

                return false;
            }

            var scene = source.scene;
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return false;
            }

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject root = roots[i];
                if (root == null || root == source)
                {
                    continue;
                }

                string siblingResultName = GetPredictedOrCurrentName(root);
                if (string.Equals(siblingResultName, proposedName, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private string GetPredictedOrCurrentName(GameObject go)
        {
            if (go == null)
            {
                return string.Empty;
            }

            if (_predictedNameById.TryGetValue(go.GetInstanceID(), out string predictedName))
            {
                return predictedName;
            }

            return go.name;
        }

        private void ApplyRename(SelectionInfo selectionInfo)
        {
            if (!selectionInfo.HasSelection)
            {
                SetStatus("No objects selected.", MessageType.Warning);
                return;
            }

            RebuildPreview(selectionInfo);

            if (_previewItems.Count == 0)
            {
                SetStatus("No valid objects to rename.", MessageType.Warning);
                return;
            }

            if (_blockOnConflicts && _previewConflictCount > 0)
            {
                SetStatus("Rename blocked because conflicts were detected.", MessageType.Warning);
                return;
            }

            _sortedObjects.Clear();
            for (int i = 0; i < _previewItems.Count; i++)
            {
                if (_previewItems[i].GameObject != null)
                {
                    _sortedObjects.Add(_previewItems[i].GameObject);
                }
            }

            Undo.RecordObjects(_sortedObjects.ToArray(), "Rename GameObjects");

            int renamedCount = 0;
            for (int i = 0; i < _previewItems.Count; i++)
            {
                RenamePreviewItem item = _previewItems[i];
                if (!item.WillChange || item.GameObject == null)
                {
                    continue;
                }

                item.GameObject.name = item.ProposedName;
                EditorUtility.SetDirty(item.GameObject);
                renamedCount++;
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
            Undo.RecordObjects(objects, "Find & Replace in Names");

            int replacedCount = 0;

            for (int i = 0; i < objects.Length; i++)
            {
                GameObject go = objects[i];
                if (go == null) continue;

                string originalName = go.name;
                if (!originalName.Contains(_findText))
                {
                    continue;
                }

                string newName = originalName.Replace(_findText, _replaceText ?? string.Empty);
                if (string.IsNullOrEmpty(newName))
                {
                    continue;
                }

                go.name = newName;
                EditorUtility.SetDirty(go);
                replacedCount++;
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

            if (!string.IsNullOrEmpty(_prefix))
            {
                _nameBuilder.Append(_prefix);
            }

            if (!string.IsNullOrEmpty(_baseName))
            {
                _nameBuilder.Append(_baseName);
            }
            else
            {
                _nameBuilder.Append(originalName);
            }

            if (_useNumbering)
            {
                _nameBuilder.Append("_");
                _nameBuilder.Append((_startIndex + index).ToString(paddingFormat));
            }

            if (!string.IsNullOrEmpty(_suffix))
            {
                _nameBuilder.Append(_suffix);
            }

            string result = _nameBuilder.ToString();

            if (!string.IsNullOrEmpty(_findText) && result.Contains(_findText))
            {
                result = result.Replace(_findText, _replaceText ?? string.Empty);
            }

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
            if (objects == null || objects.Length == 0)
            {
                return;
            }

            for (int i = 0; i < objects.Length; i++)
            {
                if (objects[i] != null)
                {
                    output.Add(objects[i]);
                }
            }

            if (output.Count == 0)
            {
                return;
            }

            if (_orderMode == OrderMode.SiblingOrder)
            {
                output.Sort(CompareBySiblingOrder);
            }
        }

        private static int CompareBySiblingOrder(GameObject a, GameObject b)
        {
            if (a == null && b == null) return 0;
            if (a == null) return 1;
            if (b == null) return -1;

            int depthA = GetHierarchyDepth(a.transform);
            int depthB = GetHierarchyDepth(b.transform);

            Transform parentA = a.transform.parent;
            Transform parentB = b.transform.parent;

            if (parentA != parentB)
            {
                if (depthA != depthB)
                {
                    return depthA.CompareTo(depthB);
                }

                int parentIdA = parentA != null ? parentA.GetInstanceID() : 0;
                int parentIdB = parentB != null ? parentB.GetInstanceID() : 0;
                return parentIdA.CompareTo(parentIdB);
            }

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
            _statusClearTime = EditorApplication.timeSinceStartup + 5.0;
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
            _hideUnchangedPreview = false;
            _blockOnConflicts = true;

            _previewItems.Clear();
            _predictedNameById.Clear();
            _previewChangeCount = 0;
            _previewConflictCount = 0;

            _lastStatusMessage = string.Empty;
            _lastStatusType = MessageType.None;

            GUI.FocusControl(null);
        }
    }
}
