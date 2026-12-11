// swift-tools-version: 6.3

// omnipage-render lays out and draws a page for OmniPage's design view with raylib, and says where it drew each
// element and character. It began as Depot's depot-render, without Hudini, which draws interfaces rather than pages.

import PackageDescription

let package = Package(
    name: "omnipage-render",
    // macOS 15 is raylib-swift's floor: a Mutex guards SetTraceLogCallback's handler.
    platforms: [.macOS(.v15)],
    dependencies: [
        .package(url: "https://github.com/tonytins/raylib-swift", branch: "main"),
    ],
    targets: [
        // Requests, layout, and page maps, which can be tested without a window, and the renderer, which needs one.
        .target(
            name: "PageRender",
            dependencies: [.product(name: "Raylib", package: "raylib-swift")],
            resources: [.copy("Resources/fonts")]
        ),
        .executableTarget(
            name: "omnipage-render",
            dependencies: ["PageRender"]
        ),
        .testTarget(
            name: "PageRenderTests",
            dependencies: ["PageRender"]
        ),
    ],
    swiftLanguageModes: [.v6]
)
