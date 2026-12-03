using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// Loads the DESI_VR scene in Play mode and checks the runtime path:
/// metadata, both volumes and the galaxies load from StreamingAssets, and
/// the renderers place them where the metadata says.
///
/// Any Debug.LogError during the test fails it (Unity Test Framework).
/// Run: Window > General > Test Runner > PlayMode, or headless:
///   Unity -batchmode -projectPath UnityProject -runTests -testPlatform PlayMode
/// </summary>
public class DESISceneTests
{
    private const string SceneName = "DESI_VR";
    private const float LoadTimeoutSeconds = 120f;

    [UnityTest]
    public IEnumerator SceneLoadsDatasetAndPlacesIt()
    {
        SceneManager.LoadScene(SceneName);
        yield return null;

        DESIDataLoader loader = Object.FindFirstObjectByType<DESIDataLoader>();
        Assert.IsNotNull(loader, "Scene has no DESIDataLoader.");

        float waited = 0f;

        while (!loader.IsLoaded && !loader.HasFailed && waited < LoadTimeoutSeconds)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        Assert.IsFalse(loader.HasFailed, "Data loading failed (see log).");
        Assert.IsTrue(loader.IsLoaded, $"Data not loaded after {LoadTimeoutSeconds} s.");

        DESIUnityMetadata metadata = loader.Metadata;
        int n = metadata.gridResolution;

        Assert.Greater(n, 0);
        Assert.AreEqual(n, loader.TwebTexture.width);
        Assert.AreEqual(n, loader.TwebTexture.depth);
        Assert.AreEqual(n, loader.DensityTexture.width);
        Assert.Greater(metadata.densityLogMax, 0f);
        Assert.Greater(metadata.densityDisplayMax, metadata.densityDisplayMin);
        Assert.AreEqual(Vector3.zero, metadata.observerPosition, "Earth should be the dataset origin.");

        Assert.Greater(loader.GalaxyPositions.Length, 0);
        Assert.AreEqual(loader.GalaxyPositions.Length, loader.GalaxyTargetIDs.Length);

        // Let the renderers initialise from the Loaded event.
        yield return null;
        yield return null;

        DESIGalaxyRenderer galaxies = Object.FindFirstObjectByType<DESIGalaxyRenderer>();
        Assert.IsNotNull(galaxies);
        Assert.IsTrue(galaxies.IsReady, "Galaxy renderer did not initialise.");
        Assert.AreEqual(loader.GalaxyPositions.Length, galaxies.GalaxyCount);

        Transform cube = loader.transform.Find("DESI Cosmic Web Volume");
        Assert.IsNotNull(cube, "Volume cube was not created.");
        Assert.That(Vector3.Distance(cube.localPosition, metadata.volumeCenter), Is.LessThan(1e-4f));
        Assert.That(Vector3.Distance(cube.localScale, metadata.volumeSize), Is.LessThan(1e-4f));

        Bounds galaxyBounds = loader.GalaxyLocalBounds;
        Assert.Greater(galaxyBounds.size.magnitude, metadata.volumeSize.magnitude,
            "Survey galaxies should extend beyond the cosmic-web volume.");

        Camera head = Camera.main;
        Assert.IsNotNull(head, "Scene has no MainCamera.");
        Assert.Greater(head.farClipPlane, galaxyBounds.extents.magnitude,
            "Far clip plane cuts off galaxies.");

        DESIVRNavigation navigation = Object.FindFirstObjectByType<DESIVRNavigation>();
        Assert.IsNotNull(navigation);
        Assert.IsNotNull(navigation.xrOrigin);
        Assert.IsNotNull(navigation.headCamera);

        // A few rendered frames with everything active.
        for (int i = 0; i < 5; i++)
            yield return null;
    }
}
