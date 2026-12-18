#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Imports the ShoreLine .unitypackage stored in the repository root.
/// The package is imported once per package revision; manual re-import remains available
/// from KAVS > Water > Import ShoreLine Package.
/// </summary>
[InitializeOnLoad]
internal static class KavsShoreLinePackageInstaller
{
    private const string PackageFileName =
        "ShoreLine_+Stylized+Water+for+URP+(Mobile+&+Desktop)_6000.0.84f1.unitypackage";

    private const string ImportStateRelativePath =
        "Library/KAVS/ShoreLineImport.sha256";

    private const string LfsPointerHeader =
        "version https://git-lfs.github.com/spec/v1";

    static KavsShoreLinePackageInstaller()
    {
        EditorApplication.delayCall += TryAutomaticImport;
    }

    [MenuItem("KAVS/Water/Import ShoreLine Package")]
    private static void ImportPackageManually()
    {
        ImportPackage(force: true);
    }

    private static void TryAutomaticImport()
    {
        if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        string packagePath = GetPackagePath();
        if (!File.Exists(packagePath))
        {
            Debug.LogWarning("[KAVS Water] ShoreLine package was not found in the repository root: " + packagePath);
            return;
        }

        if (IsGitLfsPointer(packagePath))
        {
            ShowGitLfsError();
            return;
        }

        string packageHash;
        try
        {
            packageHash = CalculateSha256(packagePath);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            return;
        }

        string statePath = GetImportStatePath();
        if (File.Exists(statePath))
        {
            string previousHash = File.ReadAllText(statePath).Trim();
            if (string.Equals(previousHash, packageHash, StringComparison.OrdinalIgnoreCase))
                return;
        }

        ImportPackage(force: false, packageHash: packageHash);
    }

    private static void ImportPackage(bool force, string packageHash = null)
    {
        if (Application.isBatchMode)
            return;

        string packagePath = GetPackagePath();
        if (!File.Exists(packagePath))
        {
            EditorUtility.DisplayDialog(
                "KAVS Water",
                "ShoreLine .unitypackage не найден в корне проекта. Проверь, что Git LFS скачал файл.",
                "OK");
            return;
        }

        if (IsGitLfsPointer(packagePath))
        {
            ShowGitLfsError();
            return;
        }

        try
        {
            if (string.IsNullOrEmpty(packageHash))
                packageHash = CalculateSha256(packagePath);

            string statePath = GetImportStatePath();
            string stateDirectory = Path.GetDirectoryName(statePath);
            if (!string.IsNullOrEmpty(stateDirectory))
                Directory.CreateDirectory(stateDirectory);

            // Write before opening Unity's importer so a domain reload cannot open it twice.
            File.WriteAllText(statePath, packageHash);

            Debug.Log("[KAVS Water] Opening ShoreLine package importer: " + packagePath);
            AssetDatabase.ImportPackage(packagePath, interactive: true);
        }
        catch (Exception exception)
        {
            Debug.LogError("[KAVS Water] Failed to start ShoreLine package import.");
            Debug.LogException(exception);
            EditorUtility.DisplayDialog(
                "KAVS Water",
                "Не удалось открыть импорт ShoreLine. Подробности смотри в Console.",
                "OK");
        }
    }

    private static string GetPackagePath()
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        return Path.Combine(projectRoot, PackageFileName);
    }

    private static string GetImportStatePath()
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        return Path.Combine(projectRoot, ImportStateRelativePath);
    }

    private static bool IsGitLfsPointer(string path)
    {
        byte[] header = new byte[128];
        using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            int read = stream.Read(header, 0, header.Length);
            string text = Encoding.ASCII.GetString(header, 0, read);
            return text.StartsWith(LfsPointerHeader, StringComparison.Ordinal);
        }
    }

    private static string CalculateSha256(string path)
    {
        using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(stream);
            StringBuilder result = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
                result.Append(hash[i].ToString("x2"));
            return result.ToString();
        }
    }

    private static void ShowGitLfsError()
    {
        const string message =
            "Вместо самого архива найден Git LFS pointer. Unity не сможет импортировать его. " +
            "Сначала скачай LFS-объекты для репозитория (GitHub Desktop должен завершить загрузку LFS), " +
            "затем перезапусти Unity. Повторный импорт также доступен через KAVS > Water.";

        Debug.LogError("[KAVS Water] " + message);
        EditorUtility.DisplayDialog("KAVS Water — Git LFS", message, "OK");
    }
}
#endif
