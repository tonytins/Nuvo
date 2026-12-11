/// Tables, laid out as CSS 2's automatic table layout does, simplified: each column is as wide as its cells need, from
/// the narrowest they can be (their longest word) to the widest (everything on one line), and the table shares out
/// what room it has between them. Cells are separated by `border-spacing`; borders don't collapse into each other.
extension Builder {
    /// A table's cells by row and column.
    struct Grid {
        struct Cell {
            var node: Int
            var row: Int
            var column: Int
            /// How many columns and rows it spans.
            var columns: Int
            var rows: Int
        }

        var captions: [Int] = []
        /// Each row's element; `nil` for one made of cells that aren't in one.
        var rows: [Int?] = []
        var cells: [Cell] = []
        var columns = 0
    }

    /// The most columns a table is laid out with; cells past them aren't drawn.
    static let maximumColumns = 1000

    /// How wide a flow measuring the widest content can be is: wider than any page.
    static let unbounded: Float = 1_000_000

    /// Lays out the table `index` in `flow`, or, in a flow that's measuring, takes the room it needs.
    mutating func table(_ index: Int, style: Style, into flow: inout Flow, tables: Int) {
        let measure = measure(table: index, style: style, tables: tables)
        switch flow.purpose {
        case .narrowest, .widest:
            let width = flow.purpose == .narrowest ? measure.narrowest : measure.widest
            _ = flow.startAtomic(style: style, width: width)
            flow.endAtomic(style: style, height: 0, box: nil, output: Flow.Output())
            return
        case .layout:
            break
        }

        let grid = grid(of: index)
        let containing = flow.containingWidth
        let padding = style.padding.map { $0.resolve(containing) }
        let border = style.borderWidth
        let across = padding[1] + padding[3] + border[1] + border[3]
        let spacing = style.borderSpacing
        let gaps = grid.columns > 0 ? spacing * Float(grid.columns + 1) : 0

        // A table's width, from its style or attribute, is its whole box's.
        var width = switch style.width {
        case let .px(pixels): pixels
        case let .percent(share): containing * share / 100
        case .auto: min(containing - style.margin[1].resolve(containing) - style.margin[3].resolve(containing), measure.widest)
        }
        width = max(width, measure.narrowest)

        let columns = columns(of: grid, spacing: spacing, tables: tables)
        let widths = share(max(0, width - across - gaps), among: columns)

        let (x, top) = flow.startAtomic(style: style, width: width)
        let contentX = x + border[3] + padding[3]
        let contentWidth = max(0, width - across)
        var cursor = top + border[0] + padding[0]
        var output = Flow.Output()

        // Captions go above the rows, as wide as they are.
        for caption in grid.captions {
            var captionFlow = Flow(x: contentX, y: cursor, width: contentWidth, style: style, fonts: fonts)
            lay([caption], into: &captionFlow, tables: tables)
            captionFlow.finish()
            cursor = captionFlow.height
            output.append(captionFlow.output)
        }

        var lefts: [Float] = []
        var left = contentX + spacing
        for columnWidth in widths {
            lefts.append(left)
            left += columnWidth + spacing
        }

        // Each cell is laid out at the top of a flow of its own, then moved to its row once the rows' heights are
        // known.
        struct Laid {
            var cell: Grid.Cell
            var x: Float
            var width: Float
            var height: Float
            var output: Flow.Output
        }
        var laid: [Laid] = []
        var heights = grid.rows.map { row -> Float in
            if let row, case let .px(pixels) = styles[row]?.height {
                return pixels
            }
            return 0
        }
        for cell in grid.cells {
            guard let cellStyle = styles[cell.node], cell.column < widths.count else {
                continue
            }
            let end = min(widths.count, cell.column + cell.columns)
            let cellWidth = widths[cell.column..<end].reduce(0, +) + spacing * Float(end - cell.column - 1)
            let cellPadding = cellStyle.padding.map { $0.resolve(cellWidth) }
            let cellBorder = cellStyle.borderWidth
            let above = cellPadding[0] + cellBorder[0]
            let below = cellPadding[2] + cellBorder[2]
            var cellFlow = Flow(
                x: lefts[cell.column] + cellPadding[3] + cellBorder[3],
                y: above,
                width: max(0, cellWidth - cellPadding[1] - cellPadding[3] - cellBorder[1] - cellBorder[3]),
                style: cellStyle,
                fonts: fonts
            )
            lay(children[cell.node], into: &cellFlow, tables: tables)
            cellFlow.finish()
            var height = max(cellFlow.height, above) + below
            if case let .px(pixels) = cellStyle.height {
                height = max(height, above + pixels + below)
            }
            laid.append(Laid(cell: cell, x: lefts[cell.column], width: cellWidth, height: height, output: cellFlow.output))
            if cell.rows == 1 {
                heights[cell.row] = max(heights[cell.row], height)
            }
        }
        // A cell that spans rows and needs more room than they have makes the last of them taller.
        for item in laid where item.cell.rows > 1 {
            let rows = item.cell.row..<min(heights.count, item.cell.row + item.cell.rows)
            let have = heights[rows].reduce(0, +) + spacing * Float(rows.count - 1)
            if let last = rows.last, item.height > have {
                heights[last] += item.height - have
            }
        }

        if !grid.rows.isEmpty {
            cursor += spacing
        }
        var tops: [Float] = []
        for height in heights {
            tops.append(cursor)
            cursor += height + spacing
        }

        // Rows first, so their backgrounds are behind their cells.
        for (row, element) in grid.rows.enumerated() {
            if let element, let rowStyle = styles[element] {
                output.boxes.append(PageLayout.Box(
                    node: element, x: contentX + spacing, y: tops[row], width: max(0, contentWidth - 2 * spacing),
                    height: heights[row], style: rowStyle, drawsBorders: false
                ))
            }
        }
        for item in laid {
            guard let cellStyle = styles[item.cell.node] else {
                continue
            }
            let rows = item.cell.row..<min(heights.count, item.cell.row + item.cell.rows)
            let height = heights[rows].reduce(0, +) + spacing * Float(rows.count - 1)
            let cellTop = tops[item.cell.row]
            output.boxes.append(PageLayout.Box(
                node: item.cell.node, x: item.x, y: cellTop, width: item.width, height: height, style: cellStyle,
                drawsBorders: true
            ))
            let share: Float = switch cellStyle.verticalAlign {
            case .top: 0
            case .middle: 0.5
            case .bottom: 1
            }
            var content = item.output
            content.shift(down: cellTop + max(0, height - item.height) * share)
            output.append(content)
        }

        // The spacing after the last row is already in the cursor.
        var height = cursor - top + padding[2] + border[2]
        if case let .px(pixels) = style.height {
            height = max(height, pixels)
        }
        flow.endAtomic(
            style: style, height: height,
            box: PageLayout.Box(node: index, x: x, y: top, width: width, height: height, style: style, drawsBorders: true),
            output: output
        )
    }

    // MARK: Rows and columns

    /// The table's rows and where each cell goes, worked out once. Cells that aren't in a row make one of their own;
    /// anything else in a table that isn't a caption, a row, or a group of rows is left out.
    mutating func grid(of table: Int) -> Grid {
        if let known = grids[table] {
            return known
        }
        var rows: [(element: Int?, cells: [Int])] = []
        var captions: [Int] = []
        var loose: [Int] = []
        // Copied, since working out a style changes the builder.
        let inTable = children[table]
        for child in inTable {
            guard let childStyle = style(of: child) else {
                continue
            }
            switch childStyle.display {
            case .caption:
                captions.append(child)
            case .row:
                if !loose.isEmpty {
                    rows.append((nil, loose))
                    loose = []
                }
                rows.append((child, cells(in: child)))
            case .rowGroup:
                if !loose.isEmpty {
                    rows.append((nil, loose))
                    loose = []
                }
                let inGroup = children[child]
                for row in inGroup {
                    switch style(of: row)?.display {
                    case .row:
                        if !loose.isEmpty {
                            rows.append((nil, loose))
                            loose = []
                        }
                        rows.append((row, cells(in: row)))
                    case .cell:
                        loose.append(row)
                    default:
                        continue
                    }
                }
                if !loose.isEmpty {
                    rows.append((nil, loose))
                    loose = []
                }
            case .cell:
                loose.append(child)
            default:
                continue
            }
        }
        if !loose.isEmpty {
            rows.append((nil, loose))
        }

        var grid = Grid(captions: captions, rows: rows.map { $0.element })
        // The row each column is taken until, by a cell above that spans down into it.
        var takenUntil: [Int] = []
        for (row, item) in rows.enumerated() {
            var column = 0
            for cell in item.cells {
                while column < takenUntil.count, takenUntil[column] > row {
                    column += 1
                }
                guard column < Self.maximumColumns else {
                    break
                }
                let attributes = nodes[cell].attributes ?? [:]
                let across = attributes["colspan"].flatMap { Int($0.trimmingCharacters(in: .whitespaces)) } ?? 1
                let columns = min(max(1, across), Self.maximumColumns - column)
                // A rowspan of 0 reaches to the last row.
                let down = attributes["rowspan"].flatMap { Int($0.trimmingCharacters(in: .whitespaces)) } ?? 1
                let rowsSpanned = min(down == 0 ? rows.count - row : max(1, down), rows.count - row)
                grid.cells.append(Grid.Cell(node: cell, row: row, column: column, columns: columns, rows: rowsSpanned))
                if takenUntil.count < column + columns {
                    takenUntil += [Int](repeating: 0, count: column + columns - takenUntil.count)
                }
                for taken in column..<(column + columns) {
                    takenUntil[taken] = max(takenUntil[taken], row + rowsSpanned)
                }
                column += columns
            }
            grid.columns = max(grid.columns, column)
        }
        grid.columns = max(grid.columns, takenUntil.count)
        grids[table] = grid
        return grid
    }

    private mutating func cells(in row: Int) -> [Int] {
        var cells: [Int] = []
        let inRow = children[row]
        for child in inRow where style(of: child)?.display == .cell {
            cells.append(child)
        }
        return cells
    }

    /// How narrow and how wide each column can be, and the share of the table a column asks for.
    struct Columns {
        var narrowest: [Float]
        var widest: [Float]
        var percent: [Float?]
    }

    // Cells that span one column set theirs first; a cell spanning more then widens the columns it spans evenly, if
    // they're too narrow for it.
    private mutating func columns(of grid: Grid, spacing: Float, tables: Int) -> Columns {
        let count = grid.columns
        var columns = Columns(
            narrowest: [Float](repeating: 0, count: count),
            widest: [Float](repeating: 0, count: count),
            percent: [Float?](repeating: nil, count: count)
        )
        for cell in grid.cells.sorted(by: { $0.columns < $1.columns }) {
            guard let style = styles[cell.node], cell.column < count else {
                continue
            }
            let measure = measure(cell: cell.node, style: style, tables: tables)
            if cell.columns == 1 {
                columns.narrowest[cell.column] = max(columns.narrowest[cell.column], measure.narrowest)
                columns.widest[cell.column] = max(columns.widest[cell.column], measure.widest)
                if case let .percent(share) = style.width {
                    columns.percent[cell.column] = max(columns.percent[cell.column] ?? 0, share)
                }
                continue
            }
            let spanned = cell.column..<min(count, cell.column + cell.columns)
            let gaps = spacing * Float(spanned.count - 1)
            Self.spread(measure.narrowest - gaps, over: spanned, in: &columns.narrowest)
            Self.spread(measure.widest - gaps, over: spanned, in: &columns.widest)
        }
        for column in 0..<count {
            columns.widest[column] = max(columns.widest[column], columns.narrowest[column])
        }
        return columns
    }

    private static func spread(_ needed: Float, over spanned: Range<Int>, in widths: inout [Float]) {
        let have = widths[spanned].reduce(0, +)
        guard needed > have, !spanned.isEmpty else {
            return
        }
        let more = (needed - have) / Float(spanned.count)
        for column in spanned {
            widths[column] += more
        }
    }

    // Shares `room` between the columns: those that ask for a share of the table get it, at least their narrowest;
    // the rest get their widest if there's room, and any room left over in proportion to it, or else something
    // between their narrowest and their widest, never less than their narrowest.
    private func share(_ room: Float, among columns: Columns) -> [Float] {
        var widths = columns.narrowest
        var others: [Int] = []
        var left = room
        for column in widths.indices {
            if let percent = columns.percent[column] {
                widths[column] = max(columns.narrowest[column], room * percent / 100)
                left -= widths[column]
            } else {
                others.append(column)
            }
        }
        let narrowest = others.reduce(0) { $0 + columns.narrowest[$1] }
        let widest = others.reduce(0) { $0 + columns.widest[$1] }
        if left >= widest {
            let extra = left - widest
            for column in others {
                widths[column] = columns.widest[column]
                    + (widest > 0 ? extra * columns.widest[column] / widest : extra / Float(others.count))
            }
        } else if left > narrowest, widest > narrowest {
            let ratio = (left - narrowest) / (widest - narrowest)
            for column in others {
                widths[column] = columns.narrowest[column] + (columns.widest[column] - columns.narrowest[column]) * ratio
            }
        }
        return widths
    }

    // MARK: Measuring

    /// How narrow and how wide the table can be: its columns' with the spacing between them and its own padding
    /// and borders, held to the width it asks for in pixels.
    private mutating func measure(table: Int, style: Style, tables: Int) -> (narrowest: Float, widest: Float) {
        if let known = measures[table] {
            return known
        }
        let grid = grid(of: table)
        let columns = columns(of: grid, spacing: style.borderSpacing, tables: tables)
        let across = style.padding[1].resolve(0) + style.padding[3].resolve(0) + style.borderWidth[1] + style.borderWidth[3]
        let gaps = grid.columns > 0 ? style.borderSpacing * Float(grid.columns + 1) : 0
        var narrowest = columns.narrowest.reduce(0, +) + gaps + across
        var widest = columns.widest.reduce(0, +) + gaps + across
        if case let .px(pixels) = style.width {
            narrowest = max(narrowest, pixels)
            widest = narrowest
        }
        measures[table] = (narrowest, widest)
        return (narrowest, widest)
    }

    /// How narrow and how wide a cell can be: what's in it laid out as narrow as it goes, then on as few lines as it
    /// can, with its padding and borders; held to at least the width it asks for in pixels.
    private mutating func measure(cell: Int, style: Style, tables: Int) -> (narrowest: Float, widest: Float) {
        if let known = measures[cell] {
            return known
        }
        let across = style.padding[1].resolve(0) + style.padding[3].resolve(0) + style.borderWidth[1] + style.borderWidth[3]
        var narrow = Flow(width: 0, style: style, purpose: .narrowest, fonts: fonts)
        lay(children[cell], into: &narrow, tables: tables)
        narrow.finish()
        var wide = Flow(width: Self.unbounded, style: style, purpose: .widest, fonts: fonts)
        lay(children[cell], into: &wide, tables: tables)
        wide.finish()
        var narrowest = narrow.widest + across
        var widest = max(narrowest, wide.widest + across)
        if case let .px(pixels) = style.width {
            narrowest = max(narrowest, pixels + across)
            widest = max(narrowest, pixels + across)
        }
        measures[cell] = (narrowest, widest)
        return (narrowest, widest)
    }
}
