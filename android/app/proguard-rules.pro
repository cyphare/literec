-dontobfuscate
-optimizationpasses 3
-allowaccessmodification

-keep public class * extends android.app.Activity
-keep public class * extends android.app.Service
-keep public class * extends android.service.quicksettings.TileService
-keep public class * extends android.content.BroadcastReceiver
-keep public class * extends android.view.View {
    public <init>(android.content.Context);
    public <init>(android.content.Context, android.util.AttributeSet);
    public <init>(android.content.Context, android.util.AttributeSet, int);
}

-dontwarn kotlin.Metadata
-dontwarn org.jetbrains.annotations.**
