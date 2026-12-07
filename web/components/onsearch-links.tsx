"use client"
import Link from "next/link";
import {StudentIcon} from "@phosphor-icons/react";
import KybernaLogo from "@/components/kyberna-logo";

export default function Navbar() {
    return (
        <nav className="w-full bg-transparent absolute bottom-0 text-black/50 z-1000 text-sm flex">
            <div className="max-w-7xl mx-auto px-10 py-5 gap-2 md:gap-5 font-semibold items-center justify-center flex md:flex-row flex-col">
                <div className="flex gap-5 justify-center items-center">
                    <Link href="/project/about" className="hover:text-black/70 transition-colors duration-100">
                        Projekt
                    </Link>
                </div>
                <div className="hidden md:block w-[1px] h-5 bg-black/50 shrink-0" />
                <div className="flex flex-row gap-1 font-medium">
                    <span>Made by</span>
                    <StudentIcon size="22"/>
                    <span>of</span>
                    <Link href="https://kyberna.cz">
                        <KybernaLogo height="18" width="18" className="mt-0.5 hover:text-[#FF4500] transition-colors duration-75"/>
                    </Link>
                </div>
            </div>
        </nav>
    );
}