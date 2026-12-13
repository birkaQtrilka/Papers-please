using UnityEngine;

public static class TextFloaterFactory
{
    private static TextFloater prefab;

    public static TextFloater Create(string text, Vector3 position, Color color)
    {
        if (prefab == null)
        {
            prefab = Resources.Load<TextFloater>("Prefabs/TextFloater");
            if (prefab == null)
            {
                Debug.LogError("TextFloater prefab (with TextFloater component) not found in Resources/Prefabs/TextFloater");
                return null;
            }
        }

        TextFloater floater = Object.Instantiate(prefab, position, Quaternion.identity);
        floater.Init(text, color);
        return floater;
    }
}