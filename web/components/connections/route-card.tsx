"use client";

import {useEffect, useState} from "react";
import {CalendarIcon, ClockIcon} from "@phosphor-icons/react";
import StatusBadge from "@/components/connections/status-badge";
import RouteLeg, {type RouteLegProps} from "@/components/connections/route-leg";
import RouteTransfer from "@/components/connections/route-transfer";
import {formatDepartureTime} from "@/lib/search-results";

export type RouteCardProps = {
    title: string;
    departureDateTime?: string;
    status?: {label: string; className: string};
    duration: string;
    date: string;
    segments: ({type: "leg"; id: string} & RouteLegProps | {type: "transfer"; id: string; duration: string})[];
};

export default function RouteCard({title, departureDateTime, status, duration, date, segments}: RouteCardProps) {
    const [now, setNow] = useState<Date | null>(null);

    useEffect(() => {
        const interval = window.setInterval(() => setNow(new Date()), 1_000);
        return () => window.clearInterval(interval);
    }, []);

    const departure = departureDateTime ? new Date(departureDateTime) : null;
    const departureHasPassed = now !== null && departure !== null
        && Number.isFinite(departure.getTime()) && departure.getTime() < now.getTime();
    const displayedTitle = now && departureDateTime
        ? formatDepartureTime(departureDateTime, now)
        : title;

    return (
        <div className="flex flex-col gap-5 p-5 rounded-xl bg-gray-50">
            <div className="flex flex-col">
                <div className="flex gap-2 items-center">
                    <h2 className={`text-xl font-semibold${departureHasPassed ? " text-gray-500" : ""}`}>
                        {displayedTitle}
                    </h2>
                    {status && <StatusBadge {...status}/>}
                </div>
                <div className="flex gap-3 text-sm text-gray-500">
                    <div className="flex items-center gap-1">
                        <ClockIcon/>
                        <span>{duration}</span>
                    </div>
                    <div className="flex items-center gap-1">
                        <CalendarIcon/>
                        <span>{date}</span>
                    </div>
                </div>
            </div>
            {segments.map(segment => segment.type === "leg"
                ? <RouteLeg key={segment.id} {...segment}/>
                : <RouteTransfer key={segment.id} duration={segment.duration}/>
            )}
        </div>
    );
}