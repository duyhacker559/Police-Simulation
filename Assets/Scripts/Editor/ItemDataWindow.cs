#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Cửa sổ quản lý mọi Item: tìm, tạo, nhân bản, xoá và sửa tại chỗ.</summary>
public class ItemDataWindow : EditorWindow
{
    private const string DefaultFolder = "Assets/Resources/Add/Item";

    private readonly List<Item> _items = new List<Item>();
    [SerializeField] private Item _selected;
    private Editor _editor;
    private string _search = "";
    private Vector2 _listScroll, _detailScroll;
    private int _typeFilter;   // 0 = tất cả

    [MenuItem("Tools/Item Manager")]
    private static void Open() => GetWindow<ItemDataWindow>("Items").minSize = new Vector2(700, 400);

    private void OnEnable() => Reload();
    private void OnProjectChange() { Reload(); Repaint(); }
    private void OnDisable() { if (_editor != null) DestroyImmediate(_editor); }

    private void Reload()
    {
        _items.Clear();
        _items.AddRange(AssetDatabase.FindAssets("t:Item")
            .Select(g => AssetDatabase.LoadAssetAtPath<Item>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(d => d != null)
            .OrderBy(d => d.name));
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

            var types = new[] { "Tất cả loại" }.Concat(System.Enum.GetNames(typeof(ItemType))).ToArray();
            _typeFilter = EditorGUILayout.Popup(_typeFilter, types);

            _listScroll = EditorGUILayout.BeginScrollView(_listScroll);
            foreach (Item d in _items)
            {
                if (d == null) continue;
                if (_typeFilter > 0 && (int)d._itemType != _typeFilter - 1) continue;
                string label = d.name;
                if (_items.Count(o => o != null && o.itemID == d.itemID) > 1) label += "  ⚠ trùng ID";
                if (label.IndexOf(_search, System.StringComparison.OrdinalIgnoreCase) < 0) continue;

                if (GUILayout.Toggle(_selected == d, label, "Button") && _selected != d)
                {
                    _selected = d;
                    GUI.FocusControl(null);
                }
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
            Editor.CreateCachedEditor(_selected, null, ref _editor);   // dùng lại ItemEditor
            _editor.OnInspectorGUI();
            EditorGUILayout.EndScrollView();
        }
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
        data.name = Path.GetFileNameWithoutExtension(path);
        data.itemID = data.name;

        AssetDatabase.CreateAsset(data, path);
        AssetDatabase.SaveAssets();
        Reload();
        _selected = data;
        _typeFilter = 0;
    }

    private void Delete()
    {
        if (!EditorUtility.DisplayDialog("Xoá Item", $"Xoá '{_selected.name}'?", "Xoá", "Huỷ")) return;
        AssetDatabase.MoveAssetToTrash(AssetDatabase.GetAssetPath(_selected));
        _selected = null;
        Reload();
        GUIUtility.ExitGUI();
    }
}
#endif
