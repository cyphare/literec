import java.io.File

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
}

val envKeystorePath = System.getenv("SIGNING_KEY_STORE_PATH")?.takeIf { it.isNotBlank() }
val defaultKeystoreFile = layout.buildDirectory.file("keystore/literec-release.jks").get().asFile
val resolvedKeystoreFile = if (envKeystorePath != null) File(envKeystorePath) else defaultKeystoreFile
val resolvedStorePass = System.getenv("SIGNING_STORE_PASSWORD")?.takeIf { it.isNotBlank() } ?: "literec123"
val resolvedKeyAlias = System.getenv("SIGNING_KEY_ALIAS")?.takeIf { it.isNotBlank() } ?: "literec"
val resolvedKeyPass = System.getenv("SIGNING_KEY_PASSWORD")?.takeIf { it.isNotBlank() } ?: "literec123"

val ensureReleaseKeystore by tasks.registering {
    outputs.file(resolvedKeystoreFile)
    doLast {
        if (!resolvedKeystoreFile.exists()) {
            resolvedKeystoreFile.parentFile?.mkdirs()
            val isWin = System.getProperty("os.name").lowercase().contains("win")
            val keytool = File(System.getProperty("java.home"), if (isWin) "bin/keytool.exe" else "bin/keytool")
            val proc = ProcessBuilder(
                keytool.absolutePath,
                "-genkeypair",
                "-v",
                "-keystore", resolvedKeystoreFile.absolutePath,
                "-keyalg", "RSA",
                "-keysize", "2048",
                "-validity", "10000",
                "-storepass", resolvedStorePass,
                "-keypass", resolvedKeyPass,
                "-alias", resolvedKeyAlias,
                "-dname", "CN=LiteRec, OU=Mobile, O=Cyphare, L=Yogyakarta, C=ID"
            ).redirectErrorStream(true).start()
            val output = proc.inputStream.bufferedReader().readText()
            val exitCode = proc.waitFor()
            if (exitCode != 0) {
                throw GradleException("keytool failed (exit $exitCode):\n$output")
            }
        }
    }
}

android {
    namespace = "com.cyphare.literec"
    compileSdk = 34

    defaultConfig {
        applicationId = "com.cyphare.literec"
        minSdk = 29
        targetSdk = 34
        versionCode = 1
        versionName = "1.0.0"
    }

    signingConfigs {
        create("release") {
            storeFile = resolvedKeystoreFile
            storePassword = resolvedStorePass
            keyAlias = resolvedKeyAlias
            keyPassword = resolvedKeyPass
            enableV1Signing = true
            enableV2Signing = true
            enableV3Signing = true
        }
    }

    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(
                getDefaultProguardFile("proguard-android-optimize.txt"),
                "proguard-rules.pro"
            )
            signingConfig = signingConfigs.getByName("release")
        }
        debug {
            isMinifyEnabled = false
            applicationIdSuffix = ".debug"
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    kotlinOptions {
        jvmTarget = "17"
    }

    packaging {
        resources {
            excludes += setOf(
                "/META-INF/{AL2.0,LGPL2.1,DEPENDENCIES,LICENSE*,NOTICE*}",
                "/META-INF/*.kotlin_module",
                "/META-INF/*.version",
                "/kotlin/**",
                "/DebugProbesKt.bin"
            )
        }
    }

    testOptions {
        unitTests.isReturnDefaultValues = true
    }
}

tasks.matching {
    it.name.contains("Release") && (it.name.contains("Signing") || it.name.contains("Package") || it.name == "preReleaseBuild")
}.configureEach {
    dependsOn(ensureReleaseKeystore)
}

dependencies {
    testImplementation("junit:junit:4.13.2")
}
