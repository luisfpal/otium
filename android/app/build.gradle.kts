plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.plugin.compose")
    id("org.jetbrains.kotlin.plugin.serialization")
}

// One number for every platform, kept in the Mac app.
val version = Regex("CFBundleShortVersionString</key><string>([0-9.]+)<").find(file("../../apple/Info.plist").readText())!!.groupValues[1]

android {
    namespace = "io.github.luisfpal.otium"
    compileSdk { version = release(37) { minorApiLevel = 2 } }
    defaultConfig {
        applicationId = "io.github.luisfpal.otium"
        minSdk = 29
        targetSdk = 36
        versionCode = version.split(".").map(String::toInt).let { it[0] * 10_000 + it.getOrElse(1) { 0 } * 100 + it.getOrElse(2) { 0 } }
        versionName = version
        testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"
        ndk { abiFilters += "arm64-v8a" }
    }
    // Android takes an update only from the key of the first version. Without the key the build stays unsigned, so a missing one fails loudly.
    val keystore = System.getenv("OTIUM_KEYSTORE")
    if (keystore != null) signingConfigs.create("release") {
        storeFile = file(keystore)
        storePassword = System.getenv("OTIUM_KEYSTORE_PASSWORD")
        keyAlias = "otium"
        keyPassword = System.getenv("OTIUM_KEYSTORE_PASSWORD")
    }
    buildTypes {
        release { signingConfig = signingConfigs.findByName("release") }
        // Tests install beside the real app and never touch its list.
        debug { applicationIdSuffix = ".test" }
    }
    buildFeatures { compose = true }
    // The engine runs its programs from files, so they must be unpacked at install.
    packaging { jniLibs { useLegacyPackaging = true }; dex { useLegacyPackaging = true } } // Packed code makes every update a quarter smaller.
    sourceSets["main"].assets.srcDir("../../shared")
    sourceSets["androidTest"].assets.srcDir("../../build/media")
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
}

dependencies {
    val engine = "0.18.1"
    implementation("io.github.junkfood02.youtubedl-android:library:$engine")
    implementation("io.github.junkfood02.youtubedl-android:ffmpeg:$engine")
    implementation(platform("androidx.compose:compose-bom:2026.12.00"))
    implementation("androidx.compose.material3:material3")
    implementation("androidx.activity:activity-compose:1.13.1")
    implementation("androidx.core:core-ktx:1.20.0")
    implementation("org.jetbrains.kotlinx:kotlinx-serialization-json:1.9.0")
    implementation("io.coil-kt.coil3:coil-compose:3.7.0")
    implementation("io.coil-kt.coil3:coil-network-okhttp:3.7.0")
    val media = "1.11.2"
    implementation("androidx.media3:media3-exoplayer:$media")
    implementation("androidx.media3:media3-exoplayer-hls:$media")
    implementation("androidx.media3:media3-session:$media")
    implementation("androidx.media3:media3-ui:$media")
    // VLC's engine, for every file the phone's own player refuses.
    implementation("org.videolan.android:libvlc-all:3.7.8")
    implementation("androidx.webkit:webkit:1.18.0")
    // VLC asks for the first Fragment library, which breaks the file pickers.
    constraints { implementation("androidx.fragment:fragment:1.9.2") }
    testImplementation("junit:junit:4.13.2")
    androidTestImplementation(platform("androidx.compose:compose-bom:2026.12.00"))
    androidTestImplementation("androidx.compose.ui:ui-test-junit4")
    androidTestImplementation("androidx.test.ext:junit:1.3.0")
    debugImplementation("androidx.compose.ui:ui-test-manifest")
}
