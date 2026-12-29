import AppKit

enum OverlayTeil: CaseIterable {
    case coach, plan

    var schluessel: String { self == .coach ? "leiste_v4" : "plan_v1" }
}

enum Fensterlage {
    static let breiten: ClosedRange<CGFloat> = 280...1200
    static let hoehen: ClosedRange<CGFloat> = 24...4000
    static let abstand: CGFloat = 5

    static func groesse(_ s: NSSize) -> NSSize {
        NSSize(width: min(max(round(s.width), breiten.lowerBound), breiten.upperBound), height: min(max(round(s.height), hoehen.lowerBound), hoehen.upperBound))
    }

    static func obenFest(_ alt: NSRect, _ neu: NSSize) -> NSRect {
        let g = groesse(neu)
        return NSRect(x: alt.minX, y: alt.maxY - g.height, width: g.width, height: g.height)
    }

    static func wachsend(_ anker: NSRect, breite: CGFloat, hoehe: CGFloat, auf schirm: NSRect) -> NSRect {
        let r = obenFest(anker, NSSize(width: breite, height: hoehe.rounded(.up)))
        return NSRect(x: r.minX, y: max(r.minY, min(schirm.minY, anker.maxY - 24)), width: r.width, height: r.height)
    }

    static func coach(auf schirm: NSRect) -> NSRect {
        NSRect(x: schirm.minX + 68, y: schirm.maxY - 62 - 385, width: 650, height: 385)
    }

    static func ausweichen(_ plan: NSRect, _ coach: NSRect, auf schirm: NSRect) -> NSRect {
        guard plan.intersects(coach) else { return plan }
        let x = min(max(plan.minX, schirm.minX), max(schirm.minX, schirm.maxX - plan.width))
        let y = min(max(plan.minY, schirm.minY), max(schirm.minY, schirm.maxY - plan.height))
        let orte = [
            NSPoint(x: x, y: coach.minY - abstand - plan.height),
            NSPoint(x: x, y: coach.maxY + abstand),
            NSPoint(x: coach.maxX + abstand, y: y),
            NSPoint(x: coach.minX - abstand - plan.width, y: y)
        ].map { NSRect(origin: $0, size: plan.size) }
        func weg(_ r: NSRect) -> CGFloat { abs(r.minX - plan.minX) + abs(r.minY - plan.minY) }
        return orte.filter(schirm.contains).min { weg($0) < weg($1) } ?? plan
    }

    static func plan(neben coach: NSRect, auf schirm: NSRect, skala: Double) -> NSRect {
        let hoch = round((coach.width < 470 * max(1, skala) ? 215 : 165) * max(1, skala))
        let g = groesse(NSSize(width: coach.width, height: hoch))
        let orte = [
            NSPoint(x: coach.minX, y: coach.minY - abstand - g.height),
            NSPoint(x: coach.minX, y: coach.maxY + abstand),
            NSPoint(x: coach.maxX + abstand, y: coach.maxY - g.height),
            NSPoint(x: coach.minX - abstand - g.width, y: coach.maxY - g.height)
        ].map { NSRect(origin: $0, size: g) }
        return orte.first { schirm.contains($0) } ?? NSRect(x: min(max(coach.minX, schirm.minX), schirm.maxX - g.width), y: schirm.minY, width: g.width, height: g.height)
    }
}
