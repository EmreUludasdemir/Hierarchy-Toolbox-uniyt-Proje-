# Hierarchy Toolbox

Unity Editor extension for scene organization.

**Version:** 1.1.0  
**Unity:** 2022.3+  
**Type:** Editor only

---

## Installation

1. Import package into your project
2. Open: **Tools > Hierarchy Toolbox**

---

## Usage

### Rename Tab

Batch rename selected GameObjects.

| Field       | Description                      |
| ----------- | -------------------------------- |
| Prefix      | Text added before name           |
| Suffix      | Text added after name            |
| Start Index | First number for sequencing      |
| Padding     | Number of digits (3 = 001)       |
| Order       | Sibling order or selection order |
| Preview     | Live old/new name preview list   |
| Conflict Check | Detects same-parent name collisions |

**Find & Replace:** Search and replace text in object names.
You can block apply automatically when conflicts are detected.

### Cleanup Tab

Scan and remove missing script references.

| Feature                 | Description                                             |
| ----------------------- | ------------------------------------------------------- |
| Use selected objects    | Scan only current selection (or whole scene hierarchy)  |
| Include children        | Include selected roots and all descendants              |
| Include inactive        | Include inactive objects while scanning                 |
| Remove Missing Scripts  | Removes missing MonoBehaviour references with Undo      |

Objects are never deleted; only missing component references are removed.

### Batch Tab

Apply properties to multiple objects at once.

| Feature          | Description                               |
| ---------------- | ----------------------------------------- |
| Tag              | Set tag on selection                      |
| Layer            | Set layer on selection                    |
| Static Flags     | Set static editor flags                   |
| Include Children | Apply operations recursively to children  |

### Align Tab

Align and distribute objects in 3D space.

| Option         | Description                                 |
| -------------- | ------------------------------------------- |
| Space          | World or local coordinates                  |
| Axis           | X, Y, or Z axis                             |
| Min/Center/Max | Align to minimum, center, or maximum pivot  |
| Distribute     | Space objects evenly between first and last |

Alignment and distribution use pivot positions (`transform.position` or `transform.localPosition`).

---

## FAQ

**Q: Where is the menu?**  
A: Tools > Hierarchy Toolbox

**Q: Why are buttons disabled?**  
A: Select GameObjects in the Hierarchy first.

**Q: Can I undo changes?**  
A: Yes, all actions support Ctrl+Z.

**Q: Does this work at runtime?**  
A: No, this is an Editor-only tool.

---

## Changelog

### 1.1.0

- Cleanup tab implemented: missing script scan and removal
- Batch tab implemented: tag, layer, static flags, include-children support
- Align tab implemented: world/local align + even distribution
- Rename tab improved: live preview and conflict blocking
- UI and documentation cleanup

### 1.0.0

- Initial release
- Rename: prefix, suffix, numbering, find/replace
