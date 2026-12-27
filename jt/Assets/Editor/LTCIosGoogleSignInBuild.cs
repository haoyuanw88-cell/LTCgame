#if UNITY_IOS
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

public static class LTCIosGoogleSignInBuild
{
    const string BundleId = "tw.edu.ncut.ltcgame";
    const string IosClientId = "98012268898-muam1697nlu53l66mctfdhbff8qc0hgv.apps.googleusercontent.com";
    // Same web OAuth audience as the Android app, already accepted by Encore.
    const string ServerClientId = "98012268898-pk8l3mvj7reh8h9vsulnd44esjnhcuf0.apps.googleusercontent.com";
    const string PackageUrl = "https://github.com/google/GoogleSignIn-iOS.git";
    const string PackageVersion = "9.2.0";

    [PostProcessBuild(50)]
    public static void ConfigureXcodeProject(BuildTarget target, string outputPath)
    {
        if (target != BuildTarget.iOS) return;

        string plistPath = Path.Combine(outputPath, "Info.plist");
        var plist = new PlistDocument();
        plist.ReadFromFile(plistPath);
        string bundleIdentifier = PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS);
        if (!string.Equals(bundleIdentifier, BundleId, StringComparison.Ordinal))
            throw new BuildFailedException("The iOS Google OAuth client is registered for " + BundleId + ".");

        plist.root.SetString("GIDClientID", IosClientId);
        plist.root.SetString("GIDServerClientID", ServerClientId);
        AddGoogleCallbackScheme(plist.root);
        plist.WriteToFile(plistPath);

        string projectPath = PBXProject.GetPBXProjectPath(outputPath);
        var project = new PBXProject();
        project.ReadFromFile(projectPath);
        string packageGuid = project.AddRemotePackageReferenceAtVersion(PackageUrl, PackageVersion);
        project.AddRemotePackageFrameworkToProject(project.GetUnityFrameworkTargetGuid(), "GoogleSignIn", packageGuid, false);
        project.WriteToFile(projectPath);
    }

    static void AddGoogleCallbackScheme(PlistElementDict root)
    {
        string scheme = string.Join(".", IosClientId.Split('.').Reverse());
        PlistElementArray urlTypes = root.values.TryGetValue("CFBundleURLTypes", out PlistElement existing)
            ? existing.AsArray()
            : root.CreateArray("CFBundleURLTypes");
        foreach (PlistElement urlType in urlTypes.values)
        {
            if (urlType.AsDict().values.TryGetValue("CFBundleURLSchemes", out PlistElement schemes) &&
                schemes.AsArray().values.Any(value => value.AsString() == scheme))
                return;
        }

        PlistElementDict googleUrl = urlTypes.AddDict();
        googleUrl.SetString("CFBundleTypeRole", "Editor");
        googleUrl.CreateArray("CFBundleURLSchemes").AddString(scheme);
    }
}
#endif
