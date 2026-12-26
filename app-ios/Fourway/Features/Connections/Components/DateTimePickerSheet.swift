import SwiftUI

enum ConnectionTimeMode: String, CaseIterable, Identifiable {
    case departure = "Odjezd"
    case arrival = "Příjezd"

    var id: Self { self }
}

struct DateTimePickerSheet: View {
    @Environment(\.dismiss) private var dismiss

    @State private var mode: ConnectionTimeMode
    @State private var selectedDate: Date
    @State private var selectsNow: Bool

    let onConfirm: (Date, ConnectionTimeMode, Bool) -> Void

    private let dateRange: ClosedRange<Date>

    init(
        initialDate: Date = .now,
        initialMode: ConnectionTimeMode = .departure,
        initialIsNow: Bool = true,
        dayCount: Int = 365,
        onConfirm: @escaping (Date, ConnectionTimeMode, Bool) -> Void
    ) {
        self.onConfirm = onConfirm
        self._mode = State(initialValue: initialMode)

        var calendar = Calendar(identifier: .gregorian)
        calendar.locale = Locale(identifier: "cs_CZ")
        calendar.timeZone = .current

        let startOfToday = calendar.startOfDay(for: .now)
        let endOfRange = calendar.date(
            byAdding: .day,
            value: max(1, dayCount) - 1,
            to: startOfToday
        ) ?? startOfToday
        self.dateRange = startOfToday...endOfRange
        self._selectedDate = State(
            initialValue: min(max(initialDate, startOfToday), endOfRange)
        )
        self._selectsNow = State(initialValue: initialIsNow)
    }

    var body: some View {
        NavigationStack {
            VStack(spacing: 16) {
                Picker("Typ času", selection: $mode) {
                    ForEach(ConnectionTimeMode.allCases) { option in
                        Text(option.rawValue).tag(option)
                    }
                }
                .pickerStyle(.segmented)

                DatePicker(
                    "Datum a čas",
                    selection: $selectedDate,
                    in: dateRange,
                    displayedComponents: [.date, .hourAndMinute]
                )
                .datePickerStyle(.wheel)
                .labelsHidden()
                .onChange(of: selectedDate) { _, newDate in
                    selectsNow = abs(newDate.timeIntervalSinceNow) < 2
                }
                .frame(maxWidth: .infinity)
                .frame(height: 190)
                .clipped()

                Button {
                    onConfirm(selectedDate, mode, selectsNow)
                    dismiss()
                } label: {
                    Text("Potvrdit")
                        .frame(maxWidth: .infinity)
                        .font(.custom("PlusJakartaSans-SemiBold", size: 16))
                }
                .buttonStyle(.glassProminent)
                .tint(Color.fourwayBlue)
                .controlSize(.large)
            }
            .padding(.horizontal, 20)
            .padding(.top, 8)
            .padding(.bottom, 16)
            .navigationTitle(mode == .departure ? "Čas odjezdu" : "Čas příjezdu")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .topBarLeading) {
                    Button("Nyní") {
                        selectedDate = Date.now
                        selectsNow = true
                        mode = .departure
                    }
                    .font(.custom("PlusJakartaSans-Medium", size: 16))
                }
            }
        }
        .presentationDetents([.height(390)])
        .presentationDragIndicator(.visible)
        .presentationBackground(Color(.systemGroupedBackground))
    }
}
