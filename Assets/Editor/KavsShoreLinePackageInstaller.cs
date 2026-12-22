#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Imports the ShoreLine .unitypackage stored under Tools/Packages/ShoreLine.
/// The package is imported once per package revision; manual re-import remains available
/// from KAVS > Water > Import ShoreLine Package.
/// </summary>
[InitializeOnLoad]
internal static class KavsShoreLinePackageInstaller
{
    private const string PackageFileName =
        "ShoreLine_Stylized_Water_URP_6000.0.84f1.unitypackage";

    private const string ImportStateRelativePath =
        "Library/KAVS/ShoreLineImport.sha256";

    private const string PendingImportStateRelativePath =
        "Library/KAVS/ShoreLineImport.pending";

    private static readonly TimeSpan PendingImportTimeout = TimeSpan.FromMinutes(30);

    private const string LfsPointerHeader =
        "version https://git-lfs.github.com/spec/v1";

    static KavsShoreLinePackageInstaller()
    {
        AssetDatabase.importPackageCompleted -= OnImportPackageCompleted;
        AssetDatabase.importPackageCompleted += OnImportPackageCompleted;
        AssetDatabase.importPackageCancelled -= OnImportPackageCancelled;
        AssetDatabase.importPackageCancelled += OnImportPackageCancelled;
        AssetDatabase.importPackageFailed -= OnImportPackageFailed;
        AssetDatabase.importPackageFailed += OnImportPackageFailed;

        EditorApplication.delayCall += TryAutomaticImport;
    }

    [MenuItem("KAVS/Water/Import ShoreLine Package")]
    private static void ImportPackageManually()
    {
        if (!EditorUtility.DisplayDialog("KAVS Water",
                "Импорт может затереть изменения KAVS в Assets/HardArtcore. Продолжить?",
                "Импортировать", "Отмена"))
            return;
        ImportPackage();
    }

    private static void TryAutomaticImport()
    {
        if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        // The package is already committed (with KAVS changes); never offer to overwrite it automatically.
        if (Directory.Exists(Path.Combine(Application.dataPath, "HardArtcore/ShoreLine/Runtime")))
            return;

        string packagePath = GetPackagePath();
        if (!File.Exists(packagePath))
        {
            Debug.LogWarning("[KAVS Water] ShoreLine package was not found under Tools/Packages/ShoreLine: " + packagePath);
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
        try
        {
            if (File.Exists(statePath))
            {
                string previousHash = File.ReadAllText(statePath).Trim();
                if (string.Equals(previousHash, packageHash, StringComparison.OrdinalIgnoreCase))
                    return;
            }

            // An import can trigger a domain reload. Keep a short-lived pending marker so the
            // reloaded editor does not launch a second interactive importer before the first ends.
            if (HasRecentPendingImport())
                return;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            return;
        }

        ImportPackage(packageHash);
    }

    private static void ImportPackage(string packageHash = null)
    {
        if (Application.isBatchMode)
            return;

        string packagePath = GetPackagePath();
        if (!File.Exists(packagePath))
        {
            EditorUtility.DisplayDialog(
                "KAVS Water",
                "ShoreLine .unitypackage не найден в Tools/Packages/ShoreLine. Проверь, что Git LFS скачал файл.",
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

            string pendingPath = GetPendingImportStatePath();
            string pendingDirectory = Path.GetDirectoryName(pendingPath);
            if (!string.IsNullOrEmpty(pendingDirectory))
                Directory.CreateDirectory(pendingDirectory);

            // The completed hash is committed only by importPackageCompleted.
            // If the user cancels or Unity reports a failure, the pending marker is removed.
            File.WriteAllText(pendingPath, packageHash);

            Debug.Log("[KAVS Water] Opening ShoreLine package importer: " + packagePath);
            UnityEditor.AssetPackage.Package.Import(packagePath, interactive: true);
        }
        catch (Exception exception)
        {
            DeletePendingImportState();
            Debug.LogError("[KAVS Water] Failed to start ShoreLine package import.");
            Debug.LogException(exception);
            EditorUtility.DisplayDialog(
                "KAVS Water",
                "Не удалось открыть импорт ShoreLine. Подробности смотри в Console.",
                "OK");
        }
    }

    private static bool IsOurPackage(string packageName)
    {
        if (string.IsNullOrWhiteSpace(packageName))
            return false;

        // Unity's import callbacks report the package name, which can be the file stem
        // rather than the original .unitypackage filename or full path.
        string normalized = packageName.Trim().Replace('\\', '/');
        int separator = normalized.LastIndexOf('/');
        string actualName = separator >= 0 ? normalized.Substring(separator + 1) : normalized;
        string expectedName = Path.GetFileNameWithoutExtension(PackageFileName);
        string actualStem = Path.GetFileNameWithoutExtension(actualName);

        return string.Equals(actualName, PackageFileName, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(actualStem, expectedName, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasRecentPendingImport()
    {
        string path = GetPendingImportStatePath();
        if (!File.Exists(path))
            return false;

        TimeSpan age = DateTime.UtcNow - File.GetLastWriteTimeUtc(path);
        if (age >= TimeSpan.Zero && age < PendingImportTimeout)
            return true;

        // Recover from an Editor crash that prevented a completion/cancel/failure callback.
        File.Delete(path);
        return false;
    }

    private static void OnImportPackageCompleted(string packageName)
    {
        if (!IsOurPackage(packageName))
            return;

        try
        {
            string pendingPath = GetPendingImportStatePath();
            if (!File.Exists(pendingPath))
                return;

            string packageHash = File.ReadAllText(pendingPath).Trim();
            if (string.IsNullOrEmpty(packageHash))
                throw new InvalidDataException("Pending ShoreLine import hash is empty.");

            string statePath = GetImportStatePath();
            string stateDirectory = Path.GetDirectoryName(statePath);
            if (!string.IsNullOrEmpty(stateDirectory))
                Directory.CreateDirectory(stateDirectory);

            File.WriteAllText(statePath, packageHash);
            File.Delete(pendingPath);
            Debug.Log("[KAVS Water] ShoreLine package import completed.");
        }
        catch (Exception exception)
        {
            Debug.LogError("[KAVS Water] Could not persist successful ShoreLine import state.");
            Debug.LogException(exception);
        }
    }

    private static void OnImportPackageCancelled(string packageName)
    {
        if (!IsOurPackage(packageName))
            return;

        DeletePendingImportState();
        Debug.LogWarning("[KAVS Water] ShoreLine package import was cancelled; it will be offered again.");
    }

    private static void OnImportPackageFailed(string packageName, string errorMessage)
    {
        if (!IsOurPackage(packageName))
            return;

        DeletePendingImportState();
        Debug.LogError("[KAVS Water] ShoreLine package import failed: " + errorMessage);
    }

    private static void DeletePendingImportState()
    {
        string path = GetPendingImportStatePath();
        if (File.Exists(path))
            File.Delete(path);
    }

    private static string GetPendingImportStatePath()
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        return Path.Combine(projectRoot, PendingImportStateRelativePath);
    }

    private static string GetPackagePath()
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        return Path.Combine(projectRoot, "Tools/Packages/ShoreLine", PackageFileName);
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
