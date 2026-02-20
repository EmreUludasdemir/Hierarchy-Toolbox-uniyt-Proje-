// FILE: Assets/YourPublisher/HierarchyToolbox/Editor/Tabs/CleanupTab.cs
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace YourPublisher.HierarchyToolbox
{
    /// <summary>
    /// Tab for cleanup operations in hierarchy.
    /// Currently supports scanning and removing missing script references.
    /// </summary>
    public sealed class CleanupTab
    {
        private Vector2 _scrollPosition;
        private Vector2 _resultsScroll;
        private bool _useSelectionIfAvailable = true;
        private bool _includeChildren = true;
        private bool _includeInactive = true;

        private readonly List<MissingScriptEntry> _scanResults = new List<MissingScriptEntry>(128);
        private readonly HashSet<int> _visitedIds = new HashSet<int>();
        private static readonly StringBuilder PathBuilder = new StringBuilder(256);

        private int _totalObjectsScanned;
        private int _totalMissingScripts;
        private string _statusMessage = string.Empty;
        private MessageType _statusType = MessageType.None;
        private double _statusClearTime;

        private struct MissingScriptEntry
        {
            public GameObject GameObject;
            public string Path;
            public int MissingCount;
        }

        public void OnGUI(SelectionInfo selectionInfo)
        {
            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);

            EditorGUILayout.LabelField("Cleanup", EditorStyles.boldLabel);
            EditorGUILayout.Space(4);

            DrawTargetOptions(selectionInfo);
            EditorGUILayout.Space(6);

            DrawActionButtons(selectionInfo);
            EditorGUILayout.Space(8);

            DrawScanSummary();
            DrawScanResults();
            DrawStatusMessage();

            EditorGUILayout.EndScrollView();
        }

        private void DrawTargetOptions(SelectionInfo selectionInfo)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Scan Target", EditorStyles.miniBoldLabel);

                using (new EditorGUI.DisabledScope(!selectionInfo.HasSelection))
                {
                    _useSelectionIfAvailable = EditorGUILayout.ToggleLeft(
                        "Use selected objects",
                        _useSelectionIfAvailable);
                }

                if (_useSelectionIfAvailable && selectionInfo.HasSelection)
                {
                    _includeChildren = EditorGUILayout.ToggleLeft("Include children", _includeChildren);
                }

                _includeInactive = EditorGUILayout.ToggleLeft("Include inactive GameObjects", _includeInactive);

                string targetSummary;
                if (_useSelectionIfAvailable && selectionInfo.HasSelection)
                {
                    targetSummary = _includeChildren
                        ? $"Target: {selectionInfo.GameObjectCount} selected object(s) and children"
                        : $"Target: {selectionInfo.GameObjectCount} selected object(s)";
                }
                else
                {
                    targetSummary = "Target: Entire loaded scene hierarchy";
                }

                EditorGUILayout.LabelField(targetSummary, EditorStyles.miniLabel);
            }
        }

        private void DrawActionButtons(SelectionInfo selectionInfo)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Scan for Missing Scripts", GUILayout.Height(28)))
                {
                    RunScan(selectionInfo);
                }

                using (new EditorGUI.DisabledScope(_totalMissingScripts <= 0))
                {
                    if (GUILayout.Button("Remove Missing Scripts", GUILayout.Height(28)))
                    {
                        RemoveMissingScripts();
                    }
                }
            }
        }

        private void DrawScanSummary()
        {
            if (_totalObjectsScanned <= 0)
            {
                EditorGUILayout.HelpBox(
                    "Run a scan to find missing script references.",
                    MessageType.Info);
                return;
            }

            MessageType summaryType = _totalMissingScripts > 0 ? MessageType.Warning : MessageType.Info;
            string summary =
                $"Scanned {_totalObjectsScanned} object(s). Missing scripts found: {_totalMissingScripts}.";
            EditorGUILayout.HelpBox(summary, summaryType);
        }

        private void DrawScanResults()
        {
            if (_scanResults.Count == 0)
            {
                return;
            }

            EditorGUILayout.LabelField("Objects with Missing Scripts", EditorStyles.miniBoldLabel);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                float maxHeight = Mathf.Min(220f, 24f + (_scanResults.Count * 20f));
                _resultsScroll = EditorGUILayout.BeginScrollView(_resultsScroll, GUILayout.MaxHeight(maxHeight));

                for (int i = 0; i < _scanResults.Count; i++)
                {
                    MissingScriptEntry entry = _scanResults[i];
                    if (entry.GameObject == null) continue;

                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.ObjectField(entry.GameObject, typeof(GameObject), true, GUILayout.Width(180));
                        EditorGUILayout.LabelField(entry.Path, EditorStyles.miniLabel);
                        GUILayout.FlexibleSpace();
                        EditorGUILayout.LabelField($"x{entry.MissingCount}", EditorStyles.boldLabel, GUILayout.Width(36));
                    }
                }

                EditorGUILayout.EndScrollView();
            }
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

        private void RunScan(SelectionInfo selectionInfo)
        {
            _scanResults.Clear();
            _visitedIds.Clear();
            _totalObjectsScanned = 0;
            _totalMissingScripts = 0;

            if (_useSelectionIfAvailable && selectionInfo.HasSelection)
            {
                CollectFromSelection(selectionInfo);
            }
            else
            {
                CollectFromLoadedScenes();
            }

            _scanResults.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));

            if (_totalMissingScripts > 0)
            {
                SetStatus($"Found {_totalMissingScripts} missing script reference(s).", MessageType.Warning);
            }
            else
            {
                SetStatus("No missing script references found.", MessageType.Info);
            }
        }

        private void CollectFromSelection(SelectionInfo selectionInfo)
        {
            GameObject[] roots = selectionInfo.GameObjects;
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject root = roots[i];
                if (root == null) continue;

                if (_includeChildren)
                {
                    ScanRecursive(root);
                }
                else
                {
                    ScanSingleObject(root);
                }
            }
        }

        private void CollectFromLoadedScenes()
        {
            int sceneCount = SceneManager.sceneCount;
            for (int i = 0; i < sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;

                GameObject[] roots = scene.GetRootGameObjects();
                for (int r = 0; r < roots.Length; r++)
                {
                    ScanRecursive(roots[r]);
                }
            }
        }

        private void ScanRecursive(GameObject go)
        {
            if (go == null) return;
            if (!_includeInactive && !go.activeInHierarchy) return;

            ScanSingleObject(go);

            Transform transform = go.transform;
            for (int i = 0; i < transform.childCount; i++)
            {
                ScanRecursive(transform.GetChild(i).gameObject);
            }
        }

        private void ScanSingleObject(GameObject go)
        {
            if (go == null) return;

            int instanceId = go.GetInstanceID();
            if (!_visitedIds.Add(instanceId))
            {
                return;
            }

            _totalObjectsScanned++;

            int missingCount = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
            if (missingCount <= 0)
            {
                return;
            }

            _totalMissingScripts += missingCount;
            _scanResults.Add(new MissingScriptEntry
            {
                GameObject = go,
                Path = BuildHierarchyPath(go.transform),
                MissingCount = missingCount
            });
        }

        private void RemoveMissingScripts()
        {
            if (_scanResults.Count == 0 || _totalMissingScripts <= 0)
            {
                SetStatus("No missing scripts found. Run scan first.", MessageType.Info);
                return;
            }

            int removedCount = 0;
            Undo.SetCurrentGroupName("Remove Missing Scripts");
            int undoGroup = Undo.GetCurrentGroup();

            for (int i = 0; i < _scanResults.Count; i++)
            {
                GameObject go = _scanResults[i].GameObject;
                if (go == null) continue;

                Undo.RegisterCompleteObjectUndo(go, "Remove Missing Scripts");
                removedCount += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(go);
                EditorUtility.SetDirty(go);
            }

            Undo.CollapseUndoOperations(undoGroup);

            if (removedCount > 0)
            {
                SetStatus($"Removed {removedCount} missing script reference(s).", MessageType.Info);
            }
            else
            {
                SetStatus("No missing scripts were removed.", MessageType.Info);
            }

            _scanResults.Clear();
            _totalMissingScripts = 0;
            _totalObjectsScanned = 0;
        }

        private static string BuildHierarchyPath(Transform transform)
        {
            if (transform == null)
            {
                return string.Empty;
            }

            PathBuilder.Clear();
            PathBuilder.Append(transform.name);

            Transform current = transform.parent;
            while (current != null)
            {
                PathBuilder.Insert(0, '/');
                PathBuilder.Insert(0, current.name);
                current = current.parent;
            }

            return PathBuilder.ToString();
        }

        private void SetStatus(string message, MessageType type)
        {
            _statusMessage = message;
            _statusType = type;
            _statusClearTime = EditorApplication.timeSinceStartup + 6.0;
        }
    }
}
