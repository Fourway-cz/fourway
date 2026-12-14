"use client";

import type {ReactNode} from "react";
import ConnectionBadge from "@/components/connections/connection-badge";
import {connectionVariants, type ConnectionVariant} from "@/components/connections/connection-variants";
import type {VehicleMode} from "@/lib/api";

export type RouteLegProps = {
    variant: ConnectionVariant;
    vehicleMode: VehicleMode;
    label: string;
    direction: string;
    departureTime: string;
    arrivalTime: string;
    departure: string;
    arrival: string;
    icons?: ReactNode;
};

export default function RouteLeg({variant, vehicleMode, label, direction, departureTime, arrivalTime, departure, arrival, icons}: RouteLegProps) {
    const {lineClassName} = connectionVariants[variant];
    return (
        <div className="flex flex-col gap-2 font-medium">
            <div className="flex gap-2 items-center">
                <ConnectionBadge variant={variant} vehicleMode={vehicleMode} label={label}/>
                <span className="text-sm font-normal">směr {direction}</span>
                {icons && <div className="flex gap-1 text-xl">{icons}</div>}
            </div>
            <div className="flex gap-2 items-stretch min-h-12">
                <div className="flex flex-col justify-between text-right">
                    <span>{departureTime}</span>
                    <span>{arrivalTime}</span>
                </div>
                <div className={`flex flex-col items-center py-1.5 ${lineClassName}`}>
                    <div className="rounded-full border-2 border-current h-2.5 w-2.5 shrink-0" />
                    <div className="flex-1 w-0.5 bg-current" />
                    <div className="rounded-full border-2 border-current bg-current h-2.5 w-2.5 shrink-0" />
                </div>
                <div className="flex flex-col justify-between text-left">
                    <span>{departure}</span>
                    <span>{arrival}</span>
                </div>
            </div>
        </div>
    );
}