using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Menu: Tools > Classroom > Setup Blackboard + Chalk + Eraser
/// Hides the classroom's old board (with its baked wooden borders), puts prefqb/BlackBoard.fbx
/// in its place, and adds a writable surface, a chalk tray, a grabbable chalk and a board eraser.
/// Safe to run again: it rebuilds "Blackboard_VR". Everything is undoable (Ctrl+Z).
/// </summary>
public static class BlackboardSetup
{
    const string ClassroomFbx = "Assets/source/Classroom.fbx";
    const string BoardFbx = "Assets/prefqb/BlackBoard.fbx";
    const string BlackTex = "Assets/prefqb/TX/Black.jpg";
    const string WoodTex = "Assets/prefqb/TX/Wood.jpg";
    const string MatFolder = "Assets/prefqb/Materials";
    const string RootName = "Blackboard_VR";

    [MenuItem("Tools/Classroom/Setup Blackboard + Chalk + Eraser")]
    public static void Run()
    {
        Transform classroom = FindClassroomInstance();
        var classroomAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ClassroomFbx);
        var boardAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BoardFbx);
        if (classroom == null || classroomAsset == null || boardAsset == null)
        {
            EditorUtility.DisplayDialog("Blackboard setup",
                "Could not find the Classroom in the open scene, or " + ClassroomFbx + " / " + BoardFbx + ".", "OK");
            return;
        }

        // ---------- 1. Measure the old board from the original classroom FBX ----------
        Bounds oldB, roomB;
        List<string> oldPaths;
        var temp = Object.Instantiate(classroomAsset);
        temp.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            temp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            temp.transform.localScale = Vector3.one;
            var all = temp.GetComponentsInChildren<Renderer>(true);
            var old = all.Where(IsOldBoard).ToList();
            if (old.Count == 0)
            {
                EditorUtility.DisplayDialog("Blackboard setup", "No 'board' mesh found in " + ClassroomFbx, "OK");
                return;
            }
            oldB = BoundsIn(temp.transform, old);
            var walls = all.Where(r => r.name.ToLower().Contains("wall") || r.name.ToLower().Contains("ground")).ToList();
            roomB = BoundsIn(temp.transform, walls.Count > 0 ? walls : all.ToList());
            oldPaths = old.Select(r => RelativePath(temp.transform, r.transform)).ToList();
        }
        finally { Object.DestroyImmediate(temp); }

        Undo.SetCurrentGroupName("Setup Blackboard");
        int undoGroup = Undo.GetCurrentGroup();

        // ---------- 2. Hide the old board + its wooden borders ----------
        foreach (var p in oldPaths)
        {
            var t = classroom.Find(p);
            if (t == null) continue; // already removed from the prefab
            Undo.RecordObject(t.gameObject, "Hide old board");
            t.gameObject.SetActive(false);
        }

        var existing = GameObject.Find(RootName);
        if (existing) Undo.DestroyObjectImmediate(existing);

        // Root sits where the old board was, aligned with the classroom
        Vector3 ls = classroom.lossyScale;
        Vector3 oldSize = Vector3.Scale(oldB.size, new Vector3(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z)));
        var root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Create blackboard");
        root.transform.SetPositionAndRotation(classroom.TransformPoint(oldB.center), classroom.rotation);
        Transform R = root.transform;

        int thin = oldSize.x < oldSize.z ? 0 : 2;     // depth axis of the board (X or Z)
        int width = thin == 0 ? 2 : 0;                // horizontal axis along the board
        float side = Mathf.Sign((roomB.center - oldB.center)[thin]);
        if (side == 0) side = 1;
        Vector3 facing = Axis(thin) * side;           // points into the room

        // ---------- 3. Place the new board FBX ----------
        var model = new GameObject("BoardModel");
        model.transform.SetParent(R, false);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(boardAsset);
        inst.transform.SetParent(model.transform, false);
        var mr = inst.GetComponentInChildren<MeshRenderer>();
        var mf = mr.GetComponent<MeshFilter>();

        // which sub-mesh is the black panel (before we swap materials)
        int panelSub = -1;
        var srcMats = mr.sharedMaterials;
        for (int i = 0; i < srcMats.Length; i++)
            if (srcMats[i] && srcMats[i].name.ToLower().Contains("board")) panelSub = i;

        // orient: thin axis like the old board, landscape, black side toward the room
        Bounds nB = BoundsIn(R, inst.GetComponentsInChildren<Renderer>());
        int newThin = MinAxis(nB.size);
        if (newThin != thin)
            inst.transform.rotation = Quaternion.FromToRotation(R.TransformDirection(Axis(newThin)), R.TransformDirection(Axis(thin))) * inst.transform.rotation;
        nB = BoundsIn(R, inst.GetComponentsInChildren<Renderer>());
        if (nB.size.y > nB.size[width])
            inst.transform.rotation = Quaternion.AngleAxis(90, R.TransformDirection(Axis(thin))) * inst.transform.rotation;

        nB = BoundsIn(R, inst.GetComponentsInChildren<Renderer>());
        Bounds pB = PanelBounds(R, mf, mr, panelSub, nB);
        float diff = pB.center[thin] - nB.center[thin];
        if (Mathf.Abs(diff) > 0.001f && Mathf.Sign(diff) != side)
            inst.transform.rotation = Quaternion.AngleAxis(180, R.up) * inst.transform.rotation;

        // uniform scale so it fits inside the old board's footprint (keeps the wood borders undistorted)
        nB = BoundsIn(R, inst.GetComponentsInChildren<Renderer>());
        float scale = Mathf.Min(oldSize[width] / nB.size[width], oldSize.y / nB.size.y);
        model.transform.localScale = Vector3.one * scale;

        // centre it; back of the new board against the wall where the old one was
        nB = BoundsIn(R, inst.GetComponentsInChildren<Renderer>());
        Vector3 off = -nB.center;
        off[thin] = (-side * oldSize[thin] * 0.5f) - (nB.center[thin] - side * nB.extents[thin]);
        model.transform.localPosition += off;
        nB = BoundsIn(R, inst.GetComponentsInChildren<Renderer>());
        pB = PanelBounds(R, mf, mr, panelSub, nB);

        // materials from prefqb/TX
        EnsureReadable(BlackTex);
        var blackT = AssetDatabase.LoadAssetAtPath<Texture2D>(BlackTex);
        var boardMat = GetOrCreateMat("BlackBoard_Board", blackT, Color.white, 0.15f);
        var woodMat = GetOrCreateMat("BlackBoard_Wood", AssetDatabase.LoadAssetAtPath<Texture2D>(WoodTex), Color.white, 0.3f);
        var newMats = new Material[srcMats.Length];
        for (int i = 0; i < newMats.Length; i++) newMats[i] = i == panelSub ? boardMat : woodMat;
        mr.sharedMaterials = newMats;
        mr.gameObject.AddComponent<MeshCollider>(); // solid board, but the writing quad sits in front of it

        // ---------- 4. Writable surface (in front of the black panel) ----------
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "WritingSurface";
        quad.transform.SetParent(R, false);
        Vector3 qp = pB.center;
        qp[thin] = pB.center[thin] + side * (pB.extents[thin] + 0.002f);
        quad.transform.localPosition = qp;
        quad.transform.localRotation = Quaternion.LookRotation(-facing, Vector3.up);
        quad.transform.localScale = new Vector3(pB.size[width], pB.size.y, 1f);
        var qr = quad.GetComponent<MeshRenderer>();
        qr.sharedMaterial = GetOrCreateMat("BlackBoard_WritingSurface", blackT, Color.white, 0.1f);
        qr.shadowCastingMode = ShadowCastingMode.Off;
        var bm = quad.AddComponent<BlackboardManager>();
        bm.baseTexture = blackT;
        bm.boardColor = AverageColor(blackT);
        bm.textureSize = 2048;
        bm.matchAspect = true;

        // ---------- 5. Chalk tray under the board ----------
        float front = nB.center[thin] + side * nB.extents[thin];
        float trayW = Mathf.Min(1.2f, nB.size[width] * 0.5f), trayH = 0.02f, trayD = 0.09f;
        var tray = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tray.name = "ChalkTray";
        tray.transform.SetParent(R, false);
        Vector3 tp = Vector3.zero;
        tp[width] = nB.center[width];
        tp.y = nB.min.y + trayH * 0.5f;
        tp[thin] = front + side * (trayD * 0.5f - 0.01f);
        tray.transform.localPosition = tp;
        tray.transform.localScale = AxisVec(width, trayW, trayH, thin, trayD);
        tray.GetComponent<Renderer>().sharedMaterial = woodMat;

        var lip = GameObject.CreatePrimitive(PrimitiveType.Cube);
        lip.name = "TrayLip";
        lip.transform.SetParent(R, false);
        Vector3 lp = tp;
        lp.y = tp.y + 0.01f;
        lp[thin] = front + side * (trayD - 0.015f);
        lip.transform.localPosition = lp;
        lip.transform.localScale = AxisVec(width, trayW, 0.035f, thin, 0.01f);
        lip.GetComponent<Renderer>().sharedMaterial = woodMat;

        float trayTop = tp.y + trayH * 0.5f;
        float restDepth = front + side * 0.035f;

        // ---------- 6. Chalk ----------
        var chalk = GameObject.CreatePrimitive(PrimitiveType.Cylinder); // has a CapsuleCollider
        chalk.name = "Chalk";
        chalk.transform.SetParent(R, false);
        chalk.transform.localScale = new Vector3(0.012f, 0.04f, 0.012f); // 8 cm long, 1.2 cm wide
        chalk.transform.localRotation = Quaternion.FromToRotation(Vector3.up, Axis(width));
        Vector3 cp = Vector3.zero;
        cp[width] = nB.center[width] - trayW * 0.2f;
        cp.y = trayTop + 0.007f;
        cp[thin] = restDepth;
        chalk.transform.localPosition = cp;
        chalk.GetComponent<Renderer>().sharedMaterial = GetOrCreateMat("Chalk_White", null, new Color(0.95f, 0.95f, 0.92f), 0.05f);
        var tip = new GameObject("Tip");
        tip.transform.SetParent(chalk.transform, false);
        tip.transform.localPosition = new Vector3(0, 0.9f, 0); // just inside the end of the chalk
        tip.transform.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward); // Z points out of the chalk
        SetupGrab(chalk, 0.02f);
        var cc = chalk.AddComponent<ChalkController>();
        cc.tip = tip.transform;
        cc.brushSize = 4;

        // ---------- 7. Board eraser (wood handle + felt pad) ----------
        var eraser = new GameObject("BoardEraser");
        eraser.transform.SetParent(R, false);
        eraser.transform.localRotation = Quaternion.FromToRotation(Vector3.right, Axis(width));
        Vector3 ep = Vector3.zero;
        ep[width] = nB.center[width] + trayW * 0.2f;
        ep.y = trayTop + 0.0235f;
        ep[thin] = restDepth;
        eraser.transform.localPosition = ep;
        MakeBlock("Handle", eraser.transform, new Vector3(0, 0.0075f, 0), new Vector3(0.14f, 0.03f, 0.05f), woodMat);
        MakeBlock("Felt", eraser.transform, new Vector3(0, -0.015f, 0), new Vector3(0.14f, 0.015f, 0.05f),
            GetOrCreateMat("Eraser_Felt", null, new Color(0.35f, 0.35f, 0.38f), 0f));
        var box = eraser.AddComponent<BoxCollider>();
        box.size = new Vector3(0.14f, 0.045f, 0.05f);
        var face = new GameObject("WipeFace");
        face.transform.SetParent(eraser.transform, false);
        face.transform.localPosition = new Vector3(0, -0.015f, 0);
        face.transform.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward); // Z points out of the felt
        SetupGrab(eraser, 0.08f);
        var se = eraser.AddComponent<SpongeEraser>();
        se.wipeFace = face.transform;
        se.eraseSize = 30;

        Undo.CollapseUndoOperations(undoGroup);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(classroom.gameObject.scene);
        Selection.activeGameObject = root;
        Debug.Log($"Blackboard setup done: old board hidden ({oldPaths.Count} mesh), new board scale {scale:0.###}.", root);
    }

    // ================== helpers ==================

    static bool IsOldBoard(Renderer r)
    {
        if (r.name.ToLower().Contains("board_l_board")) return true;
        return r.sharedMaterials.Any(m => m && m.name.ToLower() == "board");
    }

    static Transform FindClassroomInstance()
    {
        var scene = EditorSceneManager.GetActiveScene();
        foreach (var go in scene.GetRootGameObjects())
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                if (!PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)) continue;
                var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(t.gameObject);
                if (src && AssetDatabase.GetAssetPath(src) == ClassroomFbx) return t;
            }
        var byName = GameObject.Find("Classroom");
        return byName ? byName.transform : null;
    }

    static void SetupGrab(GameObject go, float mass)
    {
        var rb = go.GetComponent<Rigidbody>();
        if (rb == null) rb = go.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var g = go.AddComponent<XRGrabInteractable>();
        g.movementType = XRBaseInteractable.MovementType.VelocityTracking; // stops at the board instead of passing through
        g.useDynamicAttach = true;
    }

    static void MakeBlock(string name, Transform parent, Vector3 pos, Vector3 size, Material mat)
    {
        var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
        c.name = name;
        Object.DestroyImmediate(c.GetComponent<BoxCollider>());
        c.transform.SetParent(parent, false);
        c.transform.localPosition = pos;
        c.transform.localScale = size;
        c.GetComponent<Renderer>().sharedMaterial = mat;
    }

    static Bounds PanelBounds(Transform space, MeshFilter mf, MeshRenderer mr, int sub, Bounds fallback)
    {
        var mesh = mf ? mf.sharedMesh : null;
        if (mesh == null || sub < 0 || sub >= mesh.subMeshCount)
        {
            var b = fallback; b.Expand(new Vector3(-b.size.x * 0.1f, -b.size.y * 0.1f, -b.size.z * 0.1f)); return b;
        }
        var v = mesh.vertices;
        var idx = mesh.GetIndices(sub);
        var m = space.worldToLocalMatrix * mr.transform.localToWorldMatrix;
        Bounds res = new Bounds(m.MultiplyPoint3x4(v[idx[0]]), Vector3.zero);
        foreach (int i in idx) res.Encapsulate(m.MultiplyPoint3x4(v[i]));
        return res;
    }

    static Bounds BoundsIn(Transform space, IEnumerable<Renderer> renderers)
    {
        bool init = false;
        Bounds res = default;
        foreach (var r in renderers)
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var m = space.worldToLocalMatrix * r.transform.localToWorldMatrix;
            foreach (var v in mf.sharedMesh.vertices)
            {
                var p = m.MultiplyPoint3x4(v);
                if (!init) { res = new Bounds(p, Vector3.zero); init = true; }
                else res.Encapsulate(p);
            }
        }
        return res;
    }

    static string RelativePath(Transform root, Transform t)
    {
        var parts = new List<string>();
        for (; t != null && t != root; t = t.parent) parts.Insert(0, t.name);
        return string.Join("/", parts);
    }

    static Vector3 Axis(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;
    static int MinAxis(Vector3 s) => s.x <= s.y && s.x <= s.z ? 0 : (s.y <= s.z ? 1 : 2);

    static Vector3 AxisVec(int wAxis, float w, float h, int dAxis, float d)
    {
        var v = new Vector3(1, 1, 1);
        v[wAxis] = w; v.y = h; v[dAxis] = d;
        return v;
    }

    static void EnsureReadable(string path)
    {
        if (AssetImporter.GetAtPath(path) is TextureImporter imp && !imp.isReadable)
        {
            imp.isReadable = true;
            imp.SaveAndReimport();
        }
    }

    static Color AverageColor(Texture2D t)
    {
        if (t == null || !t.isReadable) return new Color(0.08f, 0.08f, 0.08f);
        var px = t.GetPixels32();
        long r = 0, g = 0, b = 0; int n = 0;
        for (int i = 0; i < px.Length; i += 97) { r += px[i].r; g += px[i].g; b += px[i].b; n++; }
        return new Color(r / (255f * n), g / (255f * n), b / (255f * n));
    }

    static Material GetOrCreateMat(string name, Texture2D tex, Color color, float smoothness)
    {
        if (!AssetDatabase.IsValidFolder(MatFolder)) AssetDatabase.CreateFolder("Assets/prefqb", "Materials");
        string path = MatFolder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            m = new Material(sh);
            AssetDatabase.CreateAsset(m, path);
        }
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }
}
