import SwiftUI

struct RouteTransfer: View {
    let arrivingLeg: JourneyLeg
    let departingLeg: JourneyLeg

    private var transferStopName: String? {
        arrivingLeg.stops.last?.stop.name
    }

    private var waitingTime: String? {
        let minutes = Int(departingLeg.departureTime.timeIntervalSince(arrivingLeg.arrivalTime) / 60)
        guard minutes >= 0 else { return nil }

        if minutes < 60 {
            return "\(minutes) min"
        }

        let hours = minutes / 60
        let remainingMinutes = minutes % 60
        return remainingMinutes == 0
            ? "\(hours) h"
            : "\(hours) h \(remainingMinutes) min"
    }

    var body: some View {
        HStack(spacing: 8) {
            Image(systemName: "arrow.triangle.branch")
                .font(.caption)
                .foregroundStyle(.secondary)

            Text(transferStopName.map { "Přestup · \($0)" } ?? "Přestup")
                .lineLimit(1)

            if let waitingTime {
                Text("· \(waitingTime)")
                    .fixedSize()
            }
        }
        .font(.caption)
        .foregroundStyle(.secondary)
        .padding(.leading, 16)
        .padding(.vertical, 8)
        .accessibilityElement(children: .combine)
    }
}
