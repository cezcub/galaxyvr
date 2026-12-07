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

    [UnityTest]
    public IEnumerator InteractionComponentsWorkOnLoadedData()
    {
        SceneManager.LoadScene(SceneName);
        yield return null;

        DESIDataLoader loader = Object.FindFirstObjectByType<DESIDataLoader>();

        float waited = 0f;
        while (!loader.IsLoaded && !loader.HasFailed && waited < LoadTimeoutSeconds)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        Assert.IsTrue(loader.IsLoaded);
        yield return null;

        // Wiring.
        DESIControllerInput input = Object.FindFirstObjectByType<DESIControllerInput>();
        DESIGrabNavigation grab = Object.FindFirstObjectByType<DESIGrabNavigation>();
        DESIGalaxySelector selector = Object.FindFirstObjectByType<DESIGalaxySelector>();
        DESIInfoPanel panel = Object.FindFirstObjectByType<DESIInfoPanel>();
        DESIVisualizationController views = Object.FindFirstObjectByType<DESIVisualizationController>();
        DESIComfortVignette vignette = Object.FindFirstObjectByType<DESIComfortVignette>();
        DESIPerformance performance = Object.FindFirstObjectByType<DESIPerformance>();

        Assert.IsNotNull(input);
        Assert.IsNotNull(grab);
        Assert.IsNotNull(grab.leftHand);
        Assert.IsNotNull(grab.rightHand);
        Assert.IsNotNull(selector);
        Assert.IsNotNull(selector.aim);
        Assert.IsNotNull(selector.marker);
        Assert.IsNotNull(panel);
        Assert.IsNotNull(panel.text);
        Assert.IsNotNull(vignette);
        Assert.IsNotNull(vignette.navigation);
        Assert.IsNotNull(performance);
        Assert.IsNotNull(performance.volumeRenderer);
        Assert.AreSame(input, grab.input);
        Assert.AreSame(input, selector.input);
        Assert.AreSame(panel, selector.infoPanel);
        Assert.AreSame(panel, views.infoPanel);

        DESIUnityMetadata metadata = loader.Metadata;
        Assert.Greater(metadata.lssGalaxyCount, 0);
        Assert.Less(metadata.lssGalaxyCount, loader.GalaxyPositions.Length);

        // Cosmic-web lookups: most LSS galaxies lie inside the survey map.
        int inside = 0;
        int checkedCount = Mathf.Min(2000, metadata.lssGalaxyCount);

        for (int i = 0; i < checkedCount; i++)
        {
            Vector4 g = loader.GalaxyPositions[i];

            if (loader.TrySampleVolume(new Vector3(g.x, g.y, g.z), out int webClass, out float density)
                && webClass < DESIDataLoader.OutsideSurveyClass)
            {
                Assert.GreaterOrEqual(density, 0f);
                inside++;
            }
        }

        Assert.Greater(inside, checkedCount * 0.9f, "LSS galaxies should sit inside the survey map.");

        // Survey galaxy beyond the volume: no cosmic-web class.
        Vector4 far = loader.GalaxyPositions[loader.GalaxyPositions.Length - 1];
        Assert.IsFalse(
            loader.TrySampleVolume(new Vector3(far.x, far.y, far.z), out int farClass, out _)
            && farClass < DESIDataLoader.OutsideSurveyClass);

        // Selection: aim exactly at a galaxy from Earth.
        int target = 1234;
        Vector4 t = loader.GalaxyPositions[target];
        Vector3 targetWorld = loader.transform.TransformPoint(new Vector3(t.x, t.y, t.z));

        int picked = selector.SelectAlongRay(new Ray(Vector3.zero, targetWorld));
        Vector4 p = loader.GalaxyPositions[picked];
        Vector3 pickedWorld = loader.transform.TransformPoint(new Vector3(p.x, p.y, p.z));

        Assert.That(Vector3.Angle(targetWorld, pickedWorld), Is.LessThan(0.05f),
            "Selection should pick the galaxy on the ray.");
        StringAssert.Contains(loader.GalaxyTargetIDs[picked].ToString(), panel.CurrentText);
        StringAssert.Contains("Cosmic web:", panel.CurrentText);

        yield return null;
        Assert.IsTrue(selector.marker.gameObject.activeSelf);
        Assert.That(Vector3.Distance(selector.marker.position, pickedWorld), Is.LessThan(1e-3f));

        // View modes cycle through all four and wrap.
        var seen = new System.Collections.Generic.HashSet<DESIVisualizationController.ViewMode>();
        for (int i = 0; i < 4; i++)
        {
            views.NextMode();
            seen.Add(views.CurrentMode);
        }
        Assert.AreEqual(4, seen.Count);

        // Grab reset restores the starting view.
        loader.transform.position = new Vector3(3, 1, 2);
        loader.transform.localScale = Vector3.one * 4f;
        grab.ResetView();
        Assert.AreEqual(Vector3.zero, loader.transform.position);
        Assert.AreEqual(Vector3.one, loader.transform.localScale);

        yield return null;
    }
}
