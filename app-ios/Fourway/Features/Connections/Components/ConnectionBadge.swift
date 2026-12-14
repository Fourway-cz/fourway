import SwiftUI

enum ConnectionVariant: String, CaseIterable {
    case train
    case bus
    case tram
    case trolley
    case metro
    case cableCar
    case ferry
    case walk

    init(rawValue: String) {
        switch rawValue.lowercased() {
        case "train": self = .train
        case "bus": self = .bus
        case "tram": self = .tram
        case "trolley", "trolleybus": self = .trolley
        case "metro": self = .metro
        case "cablecar", "cable_car": self = .cableCar
        case "ferry": self = .ferry
        case "walk": self = .walk
        default: self = .bus
        }
    }

    var iconName: String? {
        switch self {
        case .train: return "train"
        case .bus: return "bus"
        case .tram: return "tram"
        case .trolley: return "trolley"
        case .metro: return "metro"
        case .cableCar: return "cablecar.fill"
        case .ferry: return "ferry"
        case .walk: return nil
        }
    }

    var usesSystemIcon: Bool {
        switch self {
        case .metro, .cableCar, .ferry: return true
        default: return false
        }
    }

    var accentColor: Color {
        switch self {
        case .train: return .black
        case .bus: return .black
        case .tram: return .black
        case .trolley: return .black
        case .metro: return .black
        case .cableCar: return .black
        case .ferry: return .black
        case .walk: return .black
        }
    }
}

struct ConnectionBadge: View {
    let variant: ConnectionVariant?
    let label: String

    private let borderWidth: CGFloat = 2.5
    private let cornerRadius: CGFloat = 5

    private var activeVariant: ConnectionVariant {
        variant ?? .bus
    }

    private var badgeShape: UnevenRoundedRectangle {
        UnevenRoundedRectangle(
            topLeadingRadius: cornerRadius,
            bottomLeadingRadius: cornerRadius,
            bottomTrailingRadius: cornerRadius,
            topTrailingRadius: cornerRadius
        )
    }

    var body: some View {
        let color = activeVariant.accentColor

        HStack(spacing: 0) {
            ZStack {
                if let iconName = activeVariant.iconName {
                    if activeVariant.usesSystemIcon {
                        Image(systemName: iconName)
                            .resizable()
                            .scaledToFit()
                            .frame(width: 18, height: 18)
                            .foregroundStyle(.white)
                    } else {
                        Image(iconName)
                            .resizable()
                            .scaledToFit()
                            .frame(width: 18, height: 18)
                    }
                } else {
                    Text("↔")
                        .foregroundStyle(color)
                        .font(.custom("PlusJakartaSans-Bold", size: 16))
                }
            }
            .frame(width: 32, height: 32)
            .background(color)

            Text(label)
                .font(.custom("PlusJakartaSans-Bold", size: 16))
                .foregroundStyle(color)
                .padding(.horizontal, 10)
                .frame(height: 32)
        }
        .clipShape(badgeShape)
        .overlay {
            badgeShape
                .strokeBorder(color, lineWidth: borderWidth)
        }
        .accessibilityElement(children: .combine)
        .accessibilityLabel(label)
    }
}
