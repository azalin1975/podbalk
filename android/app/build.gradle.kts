plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.plugin.compose")
}

android {
    namespace = "io.github.azalin1975.podbalk"
    compileSdk { version = release(37) { minorApiLevel = 2 } }
    defaultConfig {
        applicationId = "nl.podbalk"   // ligt vast na de eerste upload naar Google Play
        minSdk = 31
        // Bewust 36: vanaf 37 mag een dienst die op de achtergrond startte het geluid niet dempen,
        // en dat heeft gespreksdetectie nodig. Google Play vraagt (december 2026) minstens 36.
        targetSdk = 36
        versionCode = 11
        versionName = "0.8.2"
    }
    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"))
        }
    }
    flavorDimensions += "verbinding"
    productFlavors {
        // Voor Google Play: ook rechtstreeks verbinden, via een verborgen Android-functie.
        create("play") { dimension = "verbinding" }
        // Reserve voor Google Play als die functie wordt afgekeurd: alleen officiële Android-functies.
        create("beperkt") { dimension = "verbinding" }
        // Voor de website: gelijk aan play, maar met een eigen app-ID zodat beide naast elkaar kunnen.
        create("volledig") {
            dimension = "verbinding"
            applicationIdSuffix = ".volledig"
            versionNameSuffix = "-volledig"
        }
    }
    sourceSets {
        for (name in listOf("play", "volledig")) getByName(name) {
            kotlin.directories.add("src/direct/kotlin")
            manifest.srcFile("src/direct/AndroidManifest.xml")
        }
    }
    androidResources { generateLocaleConfig = true }   // taalkeuze per app in de Android-instellingen
    buildFeatures { compose = true }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    testOptions { unitTests.isIncludeAndroidResources = true }
}

dependencies {
    implementation(platform("androidx.compose:compose-bom:2026.12.00"))
    implementation("androidx.compose.material3:material3")
    implementation("androidx.activity:activity-compose:1.13.1")
    implementation("androidx.lifecycle:lifecycle-runtime-compose:2.11.1")
    for (name in listOf("play", "volledig")) "${name}Implementation"("org.lsposed.hiddenapibypass:hiddenapibypass:6.2")
    testImplementation("junit:junit:4.13.2")
    testImplementation("org.robolectric:robolectric:4.18.1")
}
