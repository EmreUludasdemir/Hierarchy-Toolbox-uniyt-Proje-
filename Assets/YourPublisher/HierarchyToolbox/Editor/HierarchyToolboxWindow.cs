// FILE: Assets/YourPublisher/HierarchyToolbox/Editor/HierarchyToolboxWindow.cs
using UnityEditor;
using UnityEngine;

namespace YourPublisher.HierarchyToolbox
{
    /// <summary>
    /// Main EditorWindow for Hierarchy Toolbox.
    /// Provides tabbed interface for Rename, Cleanup, Batch, and Align operations.
    /// </summary>
    public sealed class HierarchyToolboxWindow : EditorWindow
    {
        private enum Tab
        {
            Rename = 0,
            Cleanup = 1,
            Batch = 2,
            Align = 3
        }

        private static readonly string[] TabNames = { "Rename", "Cleanup", "Batch", "Align" };

        private Tab _currentTab = Tab.Rename;

        // Tab instances (lazy initialized)
        private RenameTab _renameTab;
        private CleanupTab _cleanupTab;
        private BatchTab _batchTab;
        private AlignTab _alignTab;

        [MenuItem("Tools/Hierarchy Toolbox", priority = 100)]
        public static void ShowWindow()
        {
            var window = GetWindow<HierarchyToolboxWindow>();
            window.titleContent = new GUIContent("Hierarchy Toolbox", EditorGUIUtility.IconContent("d_UnityEditor.SceneHierarchyWindow").image);
            window.minSize = new Vector2(350f, 300f);
            window.Show();
        }

        private void OnEnable()
        {
            // Initialize tab instances
            _renameTab = new RenameTab();
            _cleanupTab = new CleanupTab();
            _batchTab = new BatchTab();
            _alignTab = new AlignTab();

            // Subscribe to selection changes for live updates
            Selection.selectionChanged += Repaint;
        }

        private void OnDisable()
        {
            Selection.selectionChanged -= Repaint;
        }

        private void OnGUI()
        {
            DrawTabBar();

            EditorGUILayout.Space(4);

            // Get current selection info
            var selectionInfo = GetSelectionInfo();

            // Draw selection summary
            DrawSelectionSummary(selectionInfo);

            EditorGUILayout.Space(4);

            // Draw current tab content in a scroll view
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                DrawCurrentTab(selectionInfo);
            }
        }

        private void DrawTabBar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            
            for (int i = 0; i < TabNames.Length; i++)
            {
                bool isSelected = (int)_currentTab == i;
                
                if (GUILayout.Toggle(isSelected, TabNames[i], EditorStyles.toolbarButton, GUILayout.MinWidth(60)))
                {
                    if (!isSelected)
                    {
                        _currentTab = (Tab)i;
                        GUI.FocusControl(null); // Clear focus when switching tabs
                    }
                }
            }
            
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }

        private void DrawSelectionSummary(SelectionInfo info)
        {
            string summary;
            MessageType messageType;

            if (info.GameObjectCount == 0)
            {
                summary = "No GameObjects selected. Select one or more GameObjects in the Hierarchy.";
                messageType = MessageType.Info;
            }
            else if (info.GameObjectCount == 1)
            {
                summary = $"Selected: {info.FirstObjectName}";
                messageType = MessageType.None;
            }
            else
            {
                summary = $"Selected: {info.GameObjectCount} GameObjects";
                messageType = MessageType.None;
            }

            if (messageType == MessageType.None)
            {
                EditorGUILayout.LabelField(summary, EditorStyles.boldLabel);
            }
            else
            {
                EditorGUILayout.HelpBox(summary, messageType);
            }
        }

        private void DrawCurrentTab(SelectionInfo selectionInfo)
        {
            switch (_currentTab)
            {
                case Tab.Rename:
                    _renameTab?.OnGUI(selectionInfo);
                    break;
                case Tab.Cleanup:
                    _cleanupTab?.OnGUI(selectionInfo);
                    break;
                case Tab.Batch:
                    _batchTab?.OnGUI(selectionInfo);
                    break;
                case Tab.Align:
                    _alignTab?.OnGUI(selectionInfo);
                    break;
            }
        }

        private static SelectionInfo GetSelectionInfo()
        {
            var gameObjects = Selection.gameObjects;
            
            return new SelectionInfo
            {
                GameObjects = gameObjects ?? System.Array.Empty<GameObject>(),
                GameObjectCount = gameObjects?.Length ?? 0,
                FirstObjectName = gameObjects != null && gameObjects.Length > 0 && gameObjects[0] != null 
                    ? gameObjects[0].name 
                    : string.Empty
            };
        }
    }

    /// <summary>
    /// Holds information about the current selection state.
    /// </summary>
    public struct SelectionInfo
    {
        public GameObject[] GameObjects;
        public int GameObjectCount;
        public string FirstObjectName;

        public bool HasSelection => GameObjectCount > 0;
        public bool HasMultipleSelection => GameObjectCount > 1;
    }
}
