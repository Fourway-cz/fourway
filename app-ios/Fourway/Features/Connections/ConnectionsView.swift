//
//  ConnectionsView.swift
//  Fourway
//
//  Created by Dominik Roušavý on 08.12.2026.
//

import SwiftUI

struct ConnectionsView: View {
    @State private var origin: Stop?
    @State private var destination: Stop?
    @State private var activePicker: PickerTarget?
    @State private var selectedDateTime = Date.now
    @State private var usesCurrentTime = true
    @State private var selectedTimeMode: ConnectionTimeMode = .departure
    @State private var presentedSearchParameters: ConnectionsSearchParameters?
    @State private var searchValidationMessage: String?

    private enum PickerTarget: Identifiable {
        case origin
        case destination
        case dateTime

        var id: Self { self }
    }

    private let cardShape = RoundedRectangle(cornerRadius: 20, style: .continuous)

    private var isNow: Bool {
        usesCurrentTime
    }

    private var timeModeSymbol: String {
        switch selectedTimeMode {
        case .departure:
            return "arrow.up.right.circle"
        case .arrival:
            return "arrow.down.right.circle"
        }
    }

    private var dateTimeLabel: String {
        let calendar = Calendar(identifier: .gregorian)
        let now = Date.now
        
        if isNow {
            return "Nyní"
        }
        
        let time = selectedDateTime.formatted(
            .dateTime
                .locale(Locale(identifier: "cs_CZ"))
                .hour()
                .minute()
        )
        
        if calendar.isDate(selectedDateTime, inSameDayAs: now) {
            return time
        }
        
        if let tomorrow = calendar.date(byAdding: .day, value: 1, to: now),
           calendar.isDate(selectedDateTime, inSameDayAs: tomorrow) {
            return "Zítra, \(time)"
        }
        
        let dateFormat = calendar.isDate(selectedDateTime, equalTo: now, toGranularity: .year)
        ? Date.FormatStyle(date: .numeric, time: .omitted).locale(Locale(identifier: "cs_CZ")).day().month(.abbreviated)
        : Date.FormatStyle(date: .numeric, time: .omitted).locale(Locale(identifier: "cs_CZ")).day().month(.abbreviated).year()
        
        let date = selectedDateTime.formatted(dateFormat)
        return "\(date), \(time)"
    }

    var body: some View {
        VStack(spacing: 0) {
            HStack {
                Image("fourway-big-white")
                    .resizable()
                    .scaledToFit()
                    .frame(width: 200, height: 50)
                    .padding(.top, 10)
            }
            .padding()
            
            VStack(spacing: 0) {
                Button {
                    activePicker = .origin
                } label: {
                    HStack {
                        Text(origin?.name ?? "Odkud")
                            .foregroundStyle(origin == nil ? .secondary : .primary)
                        Spacer()
                    }
                    .padding()
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                
                Divider()
                    .padding(.horizontal)
                
                Button {
                    activePicker = .destination
                } label: {
                    HStack {
                        Text(destination?.name ?? "Kam")
                            .foregroundStyle(destination == nil ? .secondary : .primary)
                        Spacer()
                    }
                    .padding()
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
            }
            .glassEffect(
                .regular
                    .tint(Color.white.opacity(0.80))
                    .interactive(),
                in: cardShape
            )
            .backgroundStyle(Color.white)
            .padding()
            
            HStack {
                Button(dateTimeLabel, systemImage: timeModeSymbol) {
                    activePicker = .dateTime
                }
                .foregroundStyle(.primary)
                .buttonStyle(.glassProminent)
                .tint(.white.opacity(0.80))
                
                Spacer()
            }
            .padding(.horizontal)

            HStack {
                Button {
                    beginSearch()
                } label: {
                    Text("Vyhledat spojení")
                        .frame(maxWidth: .infinity)
                        .font(.custom("PlusJakartaSans-SemiBold", size: 16))
                        .foregroundStyle(Color.fourwayBlue)
                }
                .buttonStyle(.glassProminent)
                .tint(.white.opacity(0.80))
                .controlSize(.large)
            }
            .padding()
        }
        .frame(maxWidth: .infinity, alignment: .top)
        .padding(.bottom, 20)
        .background(Color.fourwayBlue.ignoresSafeArea(edges: .top))
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
        .background(Color(.systemGroupedBackground).ignoresSafeArea())
        .alert("Nelze vyhledat spojení", isPresented: Binding(
            get: { searchValidationMessage != nil },
            set: { if !$0 { searchValidationMessage = nil } }
        )) {
            Button("OK", role: .cancel) {
                searchValidationMessage = nil
            }
        } message: {
            Text(searchValidationMessage ?? "")
        }
        .sheet(item: $activePicker) { target in
            switch target {
            case .origin:
                StopPickerSheet(title: "Hledat výchozí zastávku") { stop in
                    origin = stop
                }
            case .destination:
                StopPickerSheet(title: "Hledat cílovou zastávku") { stop in
                    destination = stop
                }
            case .dateTime:
                DateTimePickerSheet(
                    initialDate: selectedDateTime,
                    initialMode: selectedTimeMode,
                    initialIsNow: isNow
                ) { date, mode, selectsNow in
                    selectedDateTime = date
                    usesCurrentTime = selectsNow
                    selectedTimeMode = mode
                }
            }
        }
        .fullScreenCover(item: $presentedSearchParameters) { parameters in
            ConnectionsSearchResultsView(parameters: parameters)
        }
    }

    private func beginSearch() {
        guard let origin else {
            searchValidationMessage = "Vyber výchozí zastávku."
            return
        }
        guard let destination else {
            searchValidationMessage = "Vyber cílovou zastávku."
            return
        }
        guard origin.id != destination.id else {
            searchValidationMessage = "Výchozí a cílová zastávka musí být odlišné."
            return
        }
        guard !origin.name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty,
              !destination.name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
            searchValidationMessage = "Vybrané zastávky nejsou platné. Vyber je prosím znovu."
            return
        }

        presentedSearchParameters = ConnectionsSearchParameters(
            origin: origin,
            destination: destination,
            dateTime: isNow ? .now : selectedDateTime,
            timeMode: selectedTimeMode
        )
    }
}

#Preview {
    ZStack {
        Color(.systemGroupedBackground).ignoresSafeArea()
        VStack {
            ConnectionsView()
            Spacer()
        }
    }
}
