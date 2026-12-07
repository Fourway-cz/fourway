export interface RouteStop {
    name: string;
    time: string;
    position: [number, number];
}

export interface RouteLeg {
    line: string;
    from: RouteStop;
    to: RouteStop;
}

export interface SearchRoute {
    id: string;
    legs: RouteLeg[];
    path: [number, number][];
}

const rychnov: RouteStop = {
    name: "Rychnov nad Kněžnou",
    time: "",
    position: [50.1633, 16.2745],
};
const doudleby: RouteStop = {
    name: "Doudleby nad Orlicí",
    time: "",
    position: [50.1075, 16.2617],
};
const castolovice: RouteStop = {
    name: "Častolovice",
    time: "",
    position: [50.1291, 16.1817],
};
const tyniste: RouteStop = {
    name: "Týniště nad Orlicí",
    time: "",
    position: [50.1515, 16.0774],
};
const hradec: RouteStop = {
    name: "Hradec Králové hl.n.",
    time: "",
    position: [50.2154, 15.8222],
};

export const SEARCH_STOPS = [
    rychnov.name,
    hradec.name,
    castolovice.name,
    tyniste.name,
] as const;

export const SEARCH_ROUTES: SearchRoute[] = [
    {
        id: "os-20200",
        legs: [
            {
                line: "Os 20200",
                from: { ...rychnov, time: "4:49" },
                to: { ...hradec, time: "5:58" },
            },
        ],
        path: [rychnov.position, doudleby.position, castolovice.position, tyniste.position, hradec.position],
    },
    {
        id: "os-20232-os-25220",
        legs: [
            {
                line: "Os 20232",
                from: { ...rychnov, time: "5:25" },
                to: { ...castolovice, time: "5:38" },
            },
            {
                line: "Os 25220",
                from: { ...castolovice, time: "5:40" },
                to: { ...hradec, time: "6:36" },
            },
        ],
        path: [rychnov.position, doudleby.position, castolovice.position, tyniste.position, hradec.position],
    },
];

export function getRouteDuration(route: SearchRoute): number {
    const firstDeparture = route.legs[0]?.from.time;
    const lastArrival = route.legs.at(-1)?.to.time;
    if (!firstDeparture || !lastArrival) return 0;

    const toMinutes = (time: string) => {
        const [hours, minutes] = time.split(":").map(Number);
        return hours * 60 + minutes;
    };

    let duration = toMinutes(lastArrival) - toMinutes(firstDeparture);
    if (duration < 0) duration += 24 * 60;
    return duration;
}
