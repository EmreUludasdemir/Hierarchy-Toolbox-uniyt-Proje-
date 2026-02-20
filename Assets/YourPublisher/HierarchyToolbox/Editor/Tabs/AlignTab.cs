// FILE: Assets/YourPublisher/HierarchyToolbox/Editor/Tabs/AlignTab.cs
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace YourPublisher.HierarchyToolbox
{
    /// <summary>
    /// Tab for aligning and distributing GameObjects in 3D space.
    /// Uses transform pivot positions (world/local).
    /// </summary>
    public sealed class AlignTab
    {
        private enum CoordinateSpace
        {
            World = 0,
            Local = 1
        }

        private enum Axis
        {
            X = 0,
            Y = 1,
            Z = 2
        }

        private enum AlignMode
        {
            Min = 0,
            Center = 1,
            Max = 2
        }

        private Vector2 _scrollPosition;
        private CoordinateSpace _space = CoordinateSpace.World;
        private Axis _axis = Axis.X;
        private AlignMode _alignMode = AlignMode.Center;
        private readonly List<GameObject> _selectedObjects = new List<GameObject>(64);

        private string _statusMessage = string.Empty;
        private MessageType _statusType = MessageType.None;
        private double _statusClearTime;

        public void OnGUI(SelectionInfo selectionInfo)
        {
            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);

            EditorGUILayout.LabelField("Align & Distribute", EditorStyles.boldLabel);
            EditorGUILayout.Space(4);

            if (!selectionInfo.HasSelection)
            {
                EditorGUILayout.HelpBox(
                    "Select GameObjects to align or distribute.",
                    MessageType.Warning);
                DrawStatusMessage();
                EditorGUILayout.EndScrollView();
                return;
            }

            if (!selectionInfo.HasMultipleSelection)
            {
                EditorGUILayout.HelpBox(
                    "Select at least 2 objects for alignment and at least 3 for distribution.",
                    MessageType.Info);
            }

            DrawOptions();
            EditorGUILayout.Space(8);
            DrawActionButtons(selectionInfo);
            DrawStatusMessage();

            EditorGUILayout.EndScrollView();
        }

        private void DrawOptions()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Settings", EditorStyles.miniBoldLabel);
                _space = (CoordinateSpace)EditorGUILayout.EnumPopup("Space", _space);
                _axis = (Axis)EditorGUILayout.EnumPopup("Axis", _axis);
                _alignMode = (AlignMode)EditorGUILayout.EnumPopup("Align Mode", _alignMode);
                EditorGUILayout.LabelField(
                    "Alignment uses transform pivot positions.",
                    EditorStyles.miniLabel);
            }
        }

        private void DrawActionButtons(SelectionInfo selectionInfo)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!selectionInfo.HasMultipleSelection))
                {
                    if (GUILayout.Button("Align", GUILayout.Height(28)))
                    {
                        AlignSelection(selectionInfo);
                    }
                }

                using (new EditorGUI.DisabledScope(selectionInfo.GameObjectCount < 3))
                {
                    if (GUILayout.Button("Distribute Evenly", GUILayout.Height(28)))
                    {
                        DistributeSelection(selectionInfo);
                    }
                }
            }
        }

        private void AlignSelection(SelectionInfo selectionInfo)
        {
            CollectSelection(selectionInfo, _selectedObjects);
            if (_selectedObjects.Count < 2)
            {
                SetStatus("Select at least 2 objects to align.", MessageType.Warning);
                return;
            }

            float minValue = float.PositiveInfinity;
            float maxValue = float.NegativeInfinity;

            for (int i = 0; i < _selectedObjects.Count; i++)
            {
                Vector3 position = GetPosition(_selectedObjects[i].transform);
                float axisValue = GetAxisValue(position, _axis);
                if (axisValue < minValue) minValue = axisValue;
                if (axisValue > maxValue) maxValue = axisValue;
            }

            float targetValue;
            switch (_alignMode)
            {
                case AlignMode.Min:
                    targetValue = minValue;
                    break;
                case AlignMode.Max:
                    targetValue = maxValue;
                    break;
                default:
                    targetValue = (minValue + maxValue) * 0.5f;
                    break;
            }

            Undo.SetCurrentGroupName("Align GameObjects");
            int undoGroup = Undo.GetCurrentGroup();
            Undo.RecordObjects(_selectedObjects.ToArray(), "Align GameObjects");

            int changedCount = 0;
            for (int i = 0; i < _selectedObjects.Count; i++)
            {
                Transform transform = _selectedObjects[i].transform;
                Vector3 position = GetPosition(transform);
                float currentValue = GetAxisValue(position, _axis);
                if (Mathf.Approximately(currentValue, targetValue)) continue;

                Vector3 updated = SetAxisValue(position, _axis, targetValue);
                SetPosition(transform, updated);
                EditorUtility.SetDirty(_selectedObjects[i]);
                changedCount++;
            }

            Undo.CollapseUndoOperations(undoGroup);

            if (changedCount > 0)
            {
                SetStatus($"Aligned {changedCount} object(s).", MessageType.Info);
            }
            else
            {
                SetStatus("Objects are already aligned on this axis.", MessageType.Info);
            }
        }

        private void DistributeSelection(SelectionInfo selectionInfo)
        {
            CollectSelection(selectionInfo, _selectedObjects);
            if (_selectedObjects.Count < 3)
            {
                SetStatus("Select at least 3 objects to distribute.", MessageType.Warning);
                return;
            }

            _selectedObjects.Sort(CompareByAxisValue);

            float firstValue = GetAxisValue(GetPosition(_selectedObjects[0].transform), _axis);
            float lastValue = GetAxisValue(GetPosition(_selectedObjects[_selectedObjects.Count - 1].transform), _axis);

            if (Mathf.Approximately(firstValue, lastValue))
            {
                SetStatus("Cannot distribute: all selected objects share the same position on this axis.", MessageType.Warning);
                return;
            }

            float step = (lastValue - firstValue) / (_selectedObjects.Count - 1);

            Undo.SetCurrentGroupName("Distribute GameObjects");
            int undoGroup = Undo.GetCurrentGroup();
            Undo.RecordObjects(_selectedObjects.ToArray(), "Distribute GameObjects");

            int changedCount = 0;
            for (int i = 1; i < _selectedObjects.Count - 1; i++)
            {
                Transform transform = _selectedObjects[i].transform;
                Vector3 position = GetPosition(transform);
                float targetValue = firstValue + (step * i);
                float currentValue = GetAxisValue(position, _axis);

                if (Mathf.Approximately(currentValue, targetValue))
                {
                    continue;
                }

                Vector3 updated = SetAxisValue(position, _axis, targetValue);
                SetPosition(transform, updated);
                EditorUtility.SetDirty(_selectedObjects[i]);
                changedCount++;
            }

            Undo.CollapseUndoOperations(undoGroup);

            if (changedCount > 0)
            {
                SetStatus($"Distributed {changedCount} object(s) evenly.", MessageType.Info);
            }
            else
            {
                SetStatus("Objects are already evenly distributed.", MessageType.Info);
            }
        }

        private void CollectSelection(SelectionInfo selectionInfo, List<GameObject> output)
        {
            output.Clear();

            GameObject[] objects = selectionInfo.GameObjects;
            for (int i = 0; i < objects.Length; i++)
            {
                if (objects[i] != null)
                {
                    output.Add(objects[i]);
                }
            }
        }

        private int CompareByAxisValue(GameObject a, GameObject b)
        {
            float aValue = GetAxisValue(GetPosition(a.transform), _axis);
            float bValue = GetAxisValue(GetPosition(b.transform), _axis);
            return aValue.CompareTo(bValue);
        }

        private Vector3 GetPosition(Transform transform)
        {
            return _space == CoordinateSpace.World ? transform.position : transform.localPosition;
        }

        private void SetPosition(Transform transform, Vector3 position)
        {
            if (_space == CoordinateSpace.World)
            {
                transform.position = position;
            }
            else
            {
                transform.localPosition = position;
            }
        }

        private static float GetAxisValue(Vector3 value, Axis axis)
        {
            switch (axis)
            {
                case Axis.X:
                    return value.x;
                case Axis.Y:
                    return value.y;
                default:
                    return value.z;
            }
        }

        private static Vector3 SetAxisValue(Vector3 value, Axis axis, float newValue)
        {
            switch (axis)
            {
                case Axis.X:
                    value.x = newValue;
                    break;
                case Axis.Y:
                    value.y = newValue;
                    break;
                default:
                    value.z = newValue;
                    break;
            }

            return value;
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
