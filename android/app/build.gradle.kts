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
        versionCode = 2
        versionName = "0.2.0"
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
        // Alleen officiële Android-functies: batterij per 10% uit het Bluetooth-signaal.
        create("play") { dimension = "verbinding" }
        // Ook rechtstreeks verbinden, via een verborgen Android-functie. Niet voor Google Play.
        create("volledig") {
            dimension = "verbinding"
            applicationIdSuffix = ".volledig"   // kan zo naast de Play-versie staan
            versionNameSuffix = "-volledig"
        }
    }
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
    "volledigImplementation"("org.lsposed.hiddenapibypass:hiddenapibypass:6.2")
    testImplementation("junit:junit:4.13.2")
    testImplementation("org.robolectric:robolectric:4.18.1")
}
