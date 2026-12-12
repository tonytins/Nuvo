import Foundation
import Testing
@testable import PageMake

/// html > body (styled with `body`) > the nodes given, whose parents count from body as 0.
private func styled(body: String = "", _ inside: [Node]) -> [Node] {
    [Node(name: "html"), Node(name: "body", attributes: ["style": body], parent: 0)]
        + inside.map { Node(name: $0.name, attributes: $0.attributes, text: $0.text, parent: ($0.parent ?? -1) + 2) }
}

private func looks(_ nodes: [Node]) -> [PageLayout.Look] {
    layout(nodes).looks ?? []
}

@Suite("How text looks")
struct LookTests {
    @Test func plainTextIsBlackOnWhite() {
        let found = looks(page([Node(name: "p"), Node(text: "Hello", parent: 0)]))

        #expect(found == [PageLayout.Look(node: 3, color: "#000000", backdrop: "#ffffff", size: 16, bold: false)])
    }

    @Test func theBackdropIsTheNearestBackgroundBehindTheText() {
        let found = looks(styled(body: "background: #ffffff", [
            Node(name: "div", attributes: ["style": "background: #003366; padding: 10px"]),
            Node(name: "p", attributes: ["style": "color: #333333"], parent: 0), Node(text: "Dim", parent: 1),
        ]))

        #expect(found.map(\.color) == ["#333333"])
        #expect(found.map(\.backdrop) == ["#003366"])
    }

    @Test func theCanvasIsTheBodysBackground() {
        let found = looks(styled(body: "background: #222222; color: #eeeeee", [Node(name: "p"), Node(text: "Light", parent: 0)]))

        #expect(found.first?.backdrop == "#222222")
        #expect(found.first?.color == "#eeeeee")
    }

    @Test func aSeeThroughColorIsMixedWithWhatsBehind() {
        let found = looks(styled([
            Node(name: "p", attributes: ["style": "color: rgba(0, 0, 0, 0.5); background: rgba(0, 0, 255, 0.5)"]),
            Node(text: "Faint", parent: 0),
        ]))

        // Blue at half (128 of 255) over white, then black at half over that.
        #expect(found.first?.backdrop == "#7f7fff")
        #expect(found.first?.color == "#3f3f7f")
    }

    @Test func aBackgroundImageLeavesTheBackdropUnknown() {
        let found = looks(styled([
            Node(name: "div", attributes: ["style": "background-image: url(sky.png); background-color: #ffffff"]),
            Node(name: "p", parent: 0), Node(text: "Over a picture", parent: 1),
        ]))

        #expect(found.count == 1)
        #expect(found.first?.backdrop == nil)
    }

    @Test func aBackgroundImageThatCantBeDrawnIsPassedOver() {
        let nodes = styled([
            Node(name: "div", attributes: ["style": "background-image: url(sky.png); color: #ffffff"]),
            Node(name: "p", parent: 0), Node(text: "White on white", parent: 1),
        ])

        let found = PageLayout(nodes: nodes, width: 800, backgrounds: [], fonts: FixedFonts()).looks ?? []

        #expect(found.first?.backdrop == "#ffffff")
        #expect(found.first?.color == "#ffffff")
    }

    @Test func textFarDownALongPageFindsItsBackdrop() {
        var inside: [Node] = []
        for index in 0..<200 {
            inside += [Node(name: "p", attributes: ["style": index == 199 ? "background: #000000; color: #ffffff" : ""]),
                       Node(text: "Line \(index)", parent: inside.count)]
        }

        let found = looks(styled(inside))

        #expect(found.last?.backdrop == "#000000")
        #expect(found.dropLast().allSatisfy { $0.backdrop == "#ffffff" })
    }

    @Test func aBoxOfAbsurdHeightIsBehindTextAllTheSame() {
        let found = looks(styled([
            Node(name: "div", attributes: ["style": "background: #000000; color: #ffffff; height: 100000000000000000000000000000px"]),
            Node(text: "Tall", parent: 0),
        ]))

        #expect(found.first?.backdrop == "#000000")
    }

    @Test func anInlineBackgroundIsBehindItsOwnText() {
        let found = looks(styled([
            Node(name: "p"), Node(text: "Plain ", parent: 0),
            Node(name: "mark", attributes: ["style": "background: #ffff00"], parent: 0), Node(text: "marked", parent: 2),
        ]))

        #expect(found.first { $0.node == 3 }?.backdrop == "#ffffff")
        #expect(found.first { $0.node == 5 }?.backdrop == "#ffff00")
    }

    @Test func sizeAndBoldAreTheTexts() {
        let found = looks(styled([
            Node(name: "small", attributes: ["style": "font-size: 10px"]), Node(text: "fine print", parent: 0),
            Node(name: "b"), Node(text: "bold", parent: 2),
        ]))

        #expect(found.first { $0.node == 3 }?.size == 10)
        #expect(found.first { $0.node == 5 }?.bold == true)
    }

    @Test func spacesAloneHaveNoLook() {
        let found = looks(page([Node(name: "p"), Node(text: "   ", parent: 0), Node(name: "p"), Node(text: "\u{a0}", parent: 2)]))

        #expect(found.isEmpty)
    }

    @Test func oneLookForTextThatLooksTheSameOnEveryLine() {
        let found = layout(page([Node(name: "p"), Node(text: String(repeating: "word ", count: 100), parent: 0)]), width: 200).looks ?? []

        #expect(found.count == 1)
    }

    @Test func looksNotAskedForArentFoundOrSent() throws {
        let laidOut = PageLayout(nodes: page([Node(name: "p"), Node(text: "Hi", parent: 0)]), width: 800, findsLooks: false, fonts: FixedFonts())
        let map = try #require(try JSONSerialization.jsonObject(with: JSONEncoder().encode(laidOut)) as? [String: Any])

        #expect(laidOut.looks == nil)
        #expect(map["looks"] == nil)
        #expect(map["pieces"] != nil)
    }

    @Test func aRequestAsksForLooksOnlyWhenItSaysSo() throws {
        func read(_ json: String) throws -> RenderRequest {
            try JSONDecoder().decode(RenderRequest.self, from: Data(json.utf8))
        }

        #expect(try read(#"{"nodes":[],"width":800,"height":600,"output":"/tmp/x.png","looks":true}"#).looks == true)
        #expect(try read(#"{"nodes":[],"width":800,"height":600,"output":"/tmp/x.png"}"#).looks == nil)
    }

    @Test func theMapCarriesTheLooks() throws {
        let data = try JSONEncoder().encode(layout(page([Node(name: "p"), Node(text: "Hi", parent: 0)])))
        let map = try #require(try JSONSerialization.jsonObject(with: data) as? [String: Any])

        let looks = try #require(map["looks"] as? [[String: Any]])
        #expect(looks.first?["color"] as? String == "#000000")
        #expect(looks.first?["backdrop"] as? String == "#ffffff")
    }
}
