import SwiftUI

struct RouteLeg: View {
    let leg: JourneyLeg
    var direction: String? = nil
    var icons: [String]? = nil
    var departureStopOverride: String? = nil
    var arrivalStopOverride: String? = nil

    private var resolvedVariant: ConnectionVariant {
        variant(for: leg) ?? .bus
    }

    private var resolvedDirection: String {
        if let direction, !direction.isEmpty {
            return direction
        }
        if let lastStop = leg.stops.last?.stop.name, !lastStop.isEmpty {
            return lastStop
        }
        return leg.routeName
    }

    private var departureStopName: String {
        departureStopOverride ?? leg.stops.first?.stop.name ?? leg.routeName
    }

    private var arrivalStopName: String {
        arrivalStopOverride ?? leg.stops.last?.stop.name ?? leg.routeName
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack(spacing: 8) {
                ConnectionBadge(
                    variant: resolvedVariant,
                    label: leg.publicNumber ?? leg.routeNumber
                )

                Text("směr \(resolvedDirection)")
                    .font(.custom("PlusJakartaSans-Medium", size: 12))
                    .foregroundStyle(.secondary)
                    .lineLimit(1)

                if let icons, !icons.isEmpty {
                    HStack(spacing: 4) {
                        ForEach(icons, id: \.self) { iconName in
                            Image(systemName: iconName)
                                .font(.body)
                        }
                    }
                    .foregroundStyle(.secondary)
                }
            }

            HStack(alignment: .center, spacing: 8) {
                VStack(alignment: .trailing, spacing: 4) {
                    Text(leg.departureTime.formatted(date: .omitted, time: .shortened))
                        .font(.custom("PlusJakartaSans-Medium", size: 16))
                    Text(leg.arrivalTime.formatted(date: .omitted, time: .shortened))
                        .font(.custom("PlusJakartaSans-Medium", size: 16))
                }
                .font(.body.weight(.medium))
                .monospacedDigit()
                .fixedSize(horizontal: true, vertical: false)

                LegTimelineLine(color: lineColor(for: resolvedVariant))
                    .frame(width: 12)

                VStack(alignment: .leading, spacing: 4) {
                    Text(departureStopName)
                        .lineLimit(1)
                        .font(.custom("PlusJakartaSans-Medium", size: 16))
                    Text(arrivalStopName)
                        .lineLimit(1)
                        .font(.custom("PlusJakartaSans-Medium", size: 16))
                }
                .font(.body.weight(.medium))
                .frame(maxWidth: .infinity, alignment: .leading)
            }
            .frame(minHeight: 48)
        }
        .accessibilityElement(children: .combine)
    }

    private func lineColor(for variant: ConnectionVariant) -> Color {
        switch variant {
        case .train: return .black
        case .tram: return .black
        case .trolley: return .black
        case .metro: return .black
        case .bus: return .black
        case .cableCar: return .black
        case .ferry: return .black
        case .walk: return .black
        }
    }

    private func variant(for leg: JourneyLeg) -> ConnectionVariant? {
        if let vehicleMode = leg.vehicleMode {
            switch vehicleMode {
            case .bus: return .bus
            case .trolleybus: return .trolley
            case .tram: return .tram
            case .train: return .train
            case .metro: return .metro
            case .cableCar: return .cableCar
            case .ferry: return .ferry
            case .unknown: break
            }
        }

        let route = "\(leg.routeName) \(leg.routeNumber)".lowercased()

        if route.contains("train") || route.contains("vlak") { return .train }
        if route.contains("tram") { return .tram }
        if route.contains("trolley") || route.contains("trolej") { return .trolley }
        if route.contains("walk") || route.contains("pěš") || route.contains("chůz") { return .walk }
        if route.contains("bus") || route.contains("autobus") { return .bus }
        return nil
    }
}

private struct LegTimelineLine: View {
    let color: Color

    var body: some View {
        VStack(spacing: 0) {
            Circle()
                .strokeBorder(color, lineWidth: 2)
                .background(Circle().fill(Color.clear))
                .frame(width: 10, height: 10)

            Rectangle()
                .fill(color)
                .frame(width: 2)
                .frame(maxHeight: .infinity)

            Circle()
                .fill(color)
                .frame(width: 10, height: 10)
        }
        .padding(.vertical, 7)
    }
}
