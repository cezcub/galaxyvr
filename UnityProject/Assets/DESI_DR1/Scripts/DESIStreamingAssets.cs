using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Reads files from StreamingAssets on every platform.
///
/// On Android (Quest) StreamingAssets live inside the APK and must be
/// read with UnityWebRequest; File IO only works in the Editor and on
/// desktop.
/// </summary>
public static class DESIStreamingAssets
{
    public const string DatasetFolder = "DESI_DR1";

    public static string GetPath(params string[] parts)
    {
        string path = Path.Combine(
            Application.streamingAssetsPath,
            DatasetFolder
        );

        foreach (string part in parts)
            path = Path.Combine(path, part);

        return path;
    }

    public static IEnumerator ReadBytes(
        string path,
        Action<byte[]> onSuccess,
        Action<string> onError)
    {
        if (path.Contains("://") || path.StartsWith("jar:"))
        {
            using (UnityWebRequest request = UnityWebRequest.Get(path))
            {
                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.Success)
                {
                    onError($"{request.error}\nPath: {path}");
                    yield break;
                }

                onSuccess(request.downloadHandler.data);
            }

            yield break;
        }

        if (!File.Exists(path))
        {
            onError("File not found: " + path);
            yield break;
        }

        byte[] bytes;

        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception e)
        {
            onError($"{e.Message}\nPath: {path}");
            yield break;
        }

        onSuccess(bytes);
    }
}
