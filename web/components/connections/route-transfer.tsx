"use client";

import {PersonSimpleWalkIcon} from "@phosphor-icons/react";

export default function RouteTransfer({duration}: {duration: string}) {
    return (
        <div className="flex gap-1 items-center text-gray-500">
            <div className="h-[1px] w-full bg-gray-500"/>
            <div className="flex gap-1 items-center">
                <PersonSimpleWalkIcon/>
                <span className="text-nowrap text-sm">Přestup {duration}</span>
            </div>
            <div className="h-[1px] w-full bg-gray-500"/>
        </div>
    );
}