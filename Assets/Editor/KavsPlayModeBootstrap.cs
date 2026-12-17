using UnityEditor;
using UnityEditor.SceneManagement;

/// <summary>
/// Forces Play Mode to enter through KAVS MainMenu, regardless of which scene is open in the Editor.
/// </summary>
[InitializeOnLoad]
internal static class KavsPlayModeBootstrap
{
    private const string MainMenuScenePath = "Assets/Game/Scenes/MainMenu.unity";

    static KavsPlayModeBootstrap()
    {
        EditorApplication.delayCall += SetMainMenuAsPlayModeStartScene;
    }

    private static void SetMainMenuAsPlayModeStartScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        SceneAsset mainMenu = AssetDatabase.LoadAssetAtPath<SceneAsset>(MainMenuScenePath);
        if (mainMenu != null && EditorSceneManager.playModeStartScene != mainMenu)
            EditorSceneManager.playModeStartScene = mainMenu;
    }
}
