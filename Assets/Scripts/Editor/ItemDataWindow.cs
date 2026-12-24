#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Quản lý Item. Tên file .asset được đồng bộ theo field itemID.
/// itemName chỉ là tên hiển thị và không ảnh hưởng đến tên file.
/// </summary>
public class ItemDataWindow : EditorWindow
{
    private const string DefaultFolder = "Assets/Resources/Add/Item";

    private readonly List<Item> _items = new List<Item>();
    [SerializeField] private Item _selected;

    private Editor _editor;
    private string _search = "";
    private Vector2 _listScroll, _detailScroll;
    private int _typeFilter;

    // Giá trị Item ID gần nhất đã đồng bộ với tên file.
    private string _lastItemID;

    [MenuItem("Tools/Item Manager")]
    private static void Open()
    {
        GetWindow<ItemDataWindow>("Items").minSize = new Vector2(700, 400);
    }

    private void OnEnable()
    {
        Reload();
        CacheSelectedItemID();
    }

    private void OnProjectChange()
    {
        Reload();
        Repaint();
    }

    private void OnDisable()
    {
        if (_editor != null)
            DestroyImmediate(_editor);
    }

    private void Reload()
    {
        _items.Clear();
        _items.AddRange(AssetDatabase.FindAssets("t:Item")
            .Select(g => AssetDatabase.LoadAssetAtPath<Item>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(d => d != null)
            .OrderBy(d => d.name));
    }

    private string GetSelectedItemID()
    {
        if (_selected == null) return null;

        // Đọc đúng field itemID dùng để game tìm và load Item.
        SerializedObject so = new SerializedObject(_selected);
        so.Update();

        SerializedProperty property = so.FindProperty("itemID");
        if (property == null)
        {
            Debug.LogError("[ItemDataWindow] Không tìm thấy field 'itemID' trong Item.");
            return null;
        }

        return property.stringValue;
    }

    private void CacheSelectedItemID()
    {
        _lastItemID = GetSelectedItemID();
    }

    private void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            DrawList();
            DrawDetail();
        }
    }

    private void DrawList()
    {
        using (new EditorGUILayout.VerticalScope("box", GUILayout.Width(240)))
        {
            _search = EditorGUILayout.TextField(_search, EditorStyles.toolbarSearchField);

            var types = new[] { "Tất cả loại" }
                .Concat(System.Enum.GetNames(typeof(ItemType))).ToArray();
            _typeFilter = EditorGUILayout.Popup(_typeFilter, types);

            _listScroll = EditorGUILayout.BeginScrollView(_listScroll);
            foreach (Item d in _items)
            {
                if (d == null) continue;
                if (_typeFilter > 0 && (int)d._itemType != _typeFilter - 1) continue;

                string label = d.name;
                if (_items.Count(o => o != null && o.itemID == d.itemID) > 1)
                    label += "  ⚠ trùng ID";

                if (label.IndexOf(_search, System.StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                if (GUILayout.Toggle(_selected == d, label, "Button") && _selected != d)
                    SelectItem(d);
            }
            EditorGUILayout.EndScrollView();

            if (GUILayout.Button("+ Tạo mới")) Create(null);

            using (new EditorGUI.DisabledScope(_selected == null))
            {
                if (GUILayout.Button("Nhân bản")) Create(_selected);
                if (GUILayout.Button("Chọn trong Project")) EditorGUIUtility.PingObject(_selected);
                if (GUILayout.Button("Xoá")) Delete();
            }
        }
    }

    private void SelectItem(Item item)
    {
        _selected = item;
        CacheSelectedItemID();

        if (_editor != null)
        {
            DestroyImmediate(_editor);
            _editor = null;
        }

        GUI.FocusControl(null);
    }

    private void DrawDetail()
    {
        using (new EditorGUILayout.VerticalScope())
        {
            if (_selected == null)
            {
                EditorGUILayout.HelpBox("Chọn một Item ở bên trái.", MessageType.Info);
                return;
            }

            EditorGUILayout.LabelField(AssetDatabase.GetAssetPath(_selected), EditorStyles.miniLabel);
            _detailScroll = EditorGUILayout.BeginScrollView(_detailScroll);

            Editor.CreateCachedEditor(_selected, null, ref _editor);
            _editor.OnInspectorGUI();

            EditorGUILayout.EndScrollView();

            // ItemEditor gọi ApplyModifiedProperties() trước khi trả về.
            // Kiểm tra cả mỗi frame để Undo/Redo cũng được đồng bộ.
            SyncAssetNameWithItemID();
        }
    }

    private void SyncAssetNameWithItemID()
    {
        if (_selected == null) return;

        string currentItemID = GetSelectedItemID();
        if (currentItemID == null || currentItemID == _lastItemID)
            return;

        // Không đổi tên file khi ID còn trống.
        if (string.IsNullOrWhiteSpace(currentItemID))
            return;

        string path = AssetDatabase.GetAssetPath(_selected);
        if (string.IsNullOrEmpty(path))
            return;

        string currentFileName = Path.GetFileNameWithoutExtension(path);
        if (currentFileName == currentItemID)
        {
            _lastItemID = currentItemID;
            return;
        }

        // Đổi tên file .asset theo itemID; không sửa itemID hoặc itemName.
        string error = AssetDatabase.RenameAsset(path, currentItemID);
        if (!string.IsNullOrEmpty(error))
        {
            Debug.LogError(
                $"[ItemDataWindow] Không thể đổi tên asset thành itemID '{currentItemID}'. " +
                $"Hãy kiểm tra ID có bị trùng hoặc chứa ký tự không hợp lệ. Chi tiết: {error}",
                _selected);
            return;
        }

        _lastItemID = currentItemID;
        AssetDatabase.SaveAssets();
        Reload();
        Repaint();
    }

    private void Create(Item source)
    {
        string folder = source != null
            ? Path.GetDirectoryName(AssetDatabase.GetAssetPath(source)).Replace('\\', '/')
            : DefaultFolder;

        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
        }

        Item data = source != null ? Instantiate(source) : CreateInstance<Item>();
        string fileName = source != null ? source.name : "Item";
        string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{fileName}.asset");

        // Tên file sẽ được đồng bộ theo itemID sau khi người dùng nhập ID.
        data.name = Path.GetFileNameWithoutExtension(path);

        AssetDatabase.CreateAsset(data, path);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Reload();
        SelectItem(data);
        _typeFilter = 0;
    }

    private void Delete()
    {
        if (_selected == null) return;

        if (!EditorUtility.DisplayDialog("Xoá Item", $"Xoá '{_selected.name}'?", "Xoá", "Huỷ"))
            return;

        AssetDatabase.MoveAssetToTrash(AssetDatabase.GetAssetPath(_selected));
        _selected = null;
        _lastItemID = null;

        if (_editor != null)
        {
            DestroyImmediate(_editor);
            _editor = null;
        }

        Reload();
        GUIUtility.ExitGUI();
    }
}
#endif
