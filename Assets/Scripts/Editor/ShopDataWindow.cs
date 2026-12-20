#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Cửa sổ quản lý mọi ShopData: tìm, tạo, nhân bản, xoá và sửa tại chỗ.</summary>
public class ShopDataWindow : EditorWindow
{
    private const string DefaultFolder = "Assets/ScriptableObjects/Shop";

    private readonly List<ShopData> _items = new List<ShopData>();
    [SerializeField] private ShopData _selected;
    private Editor _editor;
    private string _search = "";
    private Vector2 _listScroll, _detailScroll;

    [MenuItem("Tools/Shop Manager")]
    private static void Open() => GetWindow<ShopDataWindow>("Shops").minSize = new Vector2(700, 400);

    private void OnEnable() => Reload();
    private void OnProjectChange() { Reload(); Repaint(); }
    private void OnDisable() { if (_editor != null) DestroyImmediate(_editor); }

    private void Reload()
    {
        _items.Clear();
        _items.AddRange(AssetDatabase.FindAssets("t:ShopData")
            .Select(g => AssetDatabase.LoadAssetAtPath<ShopData>(AssetDatabase.GUIDToAssetPath(g)))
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

            _listScroll = EditorGUILayout.BeginScrollView(_listScroll);
            foreach (ShopData d in _items)
            {
                if (d == null) continue;
                string label = d.name + (d.canSell ? "  (thu mua)" : $"  ({d.shop?.Count ?? 0})");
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
                EditorGUILayout.HelpBox("Chọn một Shop ở bên trái.", MessageType.Info);
                return;
            }

            EditorGUILayout.LabelField(AssetDatabase.GetAssetPath(_selected), EditorStyles.miniLabel);
            _detailScroll = EditorGUILayout.BeginScrollView(_detailScroll);
            Editor.CreateCachedEditor(_selected, null, ref _editor);   // dùng lại ShopDataEditor
            _editor.OnInspectorGUI();
            EditorGUILayout.EndScrollView();
        }
    }

    private void Create(ShopData source)
    {
        string folder = source != null
            ? Path.GetDirectoryName(AssetDatabase.GetAssetPath(source)).Replace('\\', '/')
            : _items.Count > 0
                ? Path.GetDirectoryName(AssetDatabase.GetAssetPath(_items[0])).Replace('\\', '/')
                : DefaultFolder;
        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
        }

        ShopData data = source != null ? Instantiate(source) : CreateInstance<ShopData>();
        string fileName = source != null ? source.name : "ShopData";
        string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{fileName}.asset");
        data.name = Path.GetFileNameWithoutExtension(path);

        AssetDatabase.CreateAsset(data, path);
        AssetDatabase.SaveAssets();
        Reload();
        _selected = data;
        _search = "";
    }

    private void Delete()
    {
        if (!EditorUtility.DisplayDialog("Xoá Shop", $"Xoá '{_selected.name}'?", "Xoá", "Huỷ")) return;
        AssetDatabase.MoveAssetToTrash(AssetDatabase.GetAssetPath(_selected));
        _selected = null;
        Reload();
        GUIUtility.ExitGUI();
    }
}
#endif
