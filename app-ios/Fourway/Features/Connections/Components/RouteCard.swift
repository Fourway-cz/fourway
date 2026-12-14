import SwiftUI

struct RouteCard: View {
    let journey: Journey
    let now: Date
    var originStopName: String? = nil
    var destinationStopName: String? = nil

    var body: some View {
        VStack(alignment: .leading, spacing: 20) {
            journeySummary

            VStack(alignment: .leading, spacing: 0) {
                ForEach(Array(journey.legs.enumerated()), id: \.offset) { index, leg in
                    RouteLeg(
                        leg: leg,
                        departureStopOverride: index == 0 ? originStopName : nil,
                        arrivalStopOverride: index == journey.legs.count - 1 ? destinationStopName : nil
                    )

                    if index < journey.legs.count - 1 {
                        RouteTransfer(
                            arrivingLeg: leg,
                            departingLeg: journey.legs[index + 1]
                        )
                    }
                }
            }
        }
        .padding(18)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(
            Color(.secondarySystemGroupedBackground),
            in: RoundedRectangle(cornerRadius: 16, style: .continuous)
        )
    }

    private var journeySummary: some View {
        VStack(alignment: .leading, spacing: 8) {
            let headline = departureHeadline(at: now)

            Text(headline)
                .font(.custom("PlusJakartaSans-Bold", size: 20))
                .contentTransition(.numericText(countsDown: true))
                .monospacedDigit()
                .animation(.snappy, value: headline)

            HStack(spacing: 12) {
                summaryItem(icon: "calendar", value: formattedDepartureDate)
                summaryItem(icon: "clock", value: formattedDuration)
            }
            .font(.subheadline)
            .foregroundStyle(.secondary)
        }
    }

    private func departureHeadline(at now: Date) -> String {
        let departure = journey.departureTime
        let interval = departure.timeIntervalSince(now)
        let calendar = Calendar.current
        let time = departure.formatted(
            Date.FormatStyle(date: .omitted, time: .shortened).locale(Locale(identifier: "cs_CZ"))
        )

        if calendar.isDate(departure, equalTo: now, toGranularity: .minute) {
            return "nyní"
        }

        if interval < 0 && interval >= -10 * 60 {
            let minutesAgo = Int((-interval / 60).rounded(.up))
            let minuteLabel: String

            minuteLabel = minutesAgo == 1 ? "minutou" : "minutami"

            return "před \(minutesAgo) \(minuteLabel)"
        }

        if interval >= 0 && interval < 10 * 60 {
            let totalSeconds = Int(interval)
            let minutes = totalSeconds / 60
            let seconds = totalSeconds % 60
            return minutes == 0
                ? "za \(seconds)s"
                : "za \(minutes)min \(seconds)s"
        }

        if interval >= 10 * 60 && interval < 60 * 60 {
            return "za \(Int(interval / 60))min"
        }

        if let tomorrow = calendar.date(byAdding: .day, value: 1, to: now),
           calendar.isDate(departure, inSameDayAs: tomorrow) {
            return "zítra v \(time)"
        }

        if interval >= 60 * 60 && calendar.isDate(departure, inSameDayAs: now) {
            let totalMinutes = Int(interval / 60)
            return "za \(totalMinutes / 60)h \(totalMinutes % 60)min"
        }

        if calendar.isDate(departure, inSameDayAs: now) {
            return "dnes v \(time)"
        }

        if let yesterday = calendar.date(byAdding: .day, value: -1, to: now),
           calendar.isDate(departure, inSameDayAs: yesterday) {
            return "včera v \(time)"
        }

        let currentYear = calendar.component(.year, from: now)
        let departureYear = calendar.component(.year, from: departure)
        let dateFormatter = DateFormatter()
        dateFormatter.locale = Locale(identifier: "cs_CZ")
        dateFormatter.dateFormat = departureYear == currentYear ? "dd.MM." : "dd.MM.yyyy"
        return "\(dateFormatter.string(from: departure)) v \(time)"
    }

    private var formattedDepartureDate: String {
        let calendar = Calendar.current
        let departureYear = calendar.component(.year, from: journey.departureTime)
        let currentYear = calendar.component(.year, from: .now)
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "cs_CZ")
        formatter.dateFormat = departureYear == currentYear ? "dd.MM." : "dd.MM.yyyy"
        return formatter.string(from: journey.departureTime)
    }

    private var formattedDuration: String {
        let totalMinutes = max(0, Int(journey.arrivalTime.timeIntervalSince(journey.departureTime) / 60))
        if totalMinutes < 60 {
            return "\(totalMinutes)min"
        }

        let hours = totalMinutes / 60
        let minutes = totalMinutes % 60
        return minutes == 0 ? "\(hours)h" : "\(hours)h \(minutes)min"
    }

    private func summaryItem(icon: String, value: String) -> some View {
        HStack(spacing: 4) {
            Image(systemName: icon)
            Text(value)
                .monospacedDigit()
                .font(.custom("PlusJakartaSans-Medium", size: 14))
        }
    }
}
