#if UNITY_ANDROID
using System.IO;
using UnityEditor.Android;

public sealed class LTCAndroidGoogleSignInGradle : IPostGenerateGradleAndroidProject
{
    const string CredentialsDependency = "androidx.credentials:credentials:1.6.0";

    public int callbackOrder => 0;

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        string buildFile = Path.Combine(path, "build.gradle");
        if (File.ReadAllText(buildFile).Contains(CredentialsDependency)) return;

        File.AppendAllText(buildFile,
            "\ndependencies {\n" +
            "    implementation '" + CredentialsDependency + "'\n" +
            "    implementation 'androidx.credentials:credentials-play-services-auth:1.6.0'\n" +
            "    implementation 'com.google.android.libraries.identity.googleid:googleid:1.2.1'\n" +
            "}\n");
    }
}
#endif
