using UnityEditor;
using UnityEngine;

namespace ToonVfx
{
    static class ToonBlastMenu
    {
        [MenuItem("GameObject/VFX/Toon Blast", false, 10)]
        static void Create(MenuCommand cmd)
        {
            var go = new GameObject("Toon Blast"); GameObjectUtility.SetParentAndAlign(go, cmd.context as GameObject);
            var b = go.AddComponent<ToonBlast>(); b.loop = true; Undo.RegisterCreatedObjectUndo(go, "Create Toon Blast"); Selection.activeGameObject = go;
        }
    }
}
