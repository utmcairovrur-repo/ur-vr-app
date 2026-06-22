using UnityEngine;

public static class QuestDebug
{
    public const string PackageName = "com.UnityTechnologies.com.unity.template.urpblank";
    private const string Prefix = "[QuestApp " + PackageName + "] ";

    public static void Log(string message)
    {
        Debug.Log(Prefix + message);
    }

    public static void Warn(string message)
    {
        Debug.LogWarning(Prefix + message);
    }

    public static void Error(string message)
    {
        Debug.LogError(Prefix + message);
    }
}
