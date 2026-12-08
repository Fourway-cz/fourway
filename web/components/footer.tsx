"use client";

import Link from "next/link";
import { StudentIcon } from "@phosphor-icons/react";
import KybernaLogo from "@/components/kyberna-logo";
import Logo from "@/components/logo";

const footerNavigation = [
    {
        title: "Projekt",
        links: [
            { label: "Vyhledávač", href: "/", external: false },
            { label: "O projektu", href: "/project/about", external: false },
            { label: "Pokrytí", href: "/coverage", external: false },
        ],
    },
    {
        title: "Sleduj nás",
        links: [
            { label: "Instagram", href: "/instagram", external: true },
            { label: "TikTok", href: "/tiktok", external: true },
            { label: "Threads", href: "/threads", external: true },
            { label: "Discord", href: "/discord", external: true },
        ],
    },
];

export default function Footer() {
    return (
        <footer data-navbar-theme="dark" className="relative bg-primary text-white border-t border-white/15 overflow-hidden">
            <div className="max-w-7xl mx-auto px-4 sm:px-6 lg:px-8 pt-12 pb-6 flex flex-col">
                <div className="flex flex-col lg:flex-row justify-between items-start gap-10 pb-10 border-b border-white/10">
                    <div className="flex flex-col items-start gap-5">
                        <Link
                            href="/"
                            className="text-xl font-bold tracking-tight text-white hover:opacity-90 transition-opacity"
                        >
                            <Logo width="150" height="32" />
                        </Link>

                        <p className="text-sm leading-relaxed text-white/60 max-w-xs font-medium">
                            Věříme, že data o veřejné dopravě by měla být skutečně veřejná.
                        </p>
                    </div>

                    <div className="w-full lg:w-auto flex flex-wrap sm:flex-nowrap gap-12">
                        {footerNavigation.map((group) => (
                            <div key={group.title} className="flex flex-col">
                                <h3 className="text-lg font-bold text-white">
                                    {group.title}
                                </h3>
                                <ul className="mt-2 space-y-0.5">
                                    {group.links.map((link) => (
                                        <li key={link.label}>
                                            <Link
                                                href={link.href}
                                                {...(link.external
                                                    ? { target: "_blank", rel: "noopener noreferrer" }
                                                    : {})}
                                                className="text-sm font-medium text-white/60 hover:text-white duration-200"
                                            >
                                                {link.label}
                                            </Link>
                                        </li>
                                    ))}
                                </ul>
                            </div>
                        ))}
                    </div>
                </div>

                <div className="pt-6 flex flex-col sm:flex-row justify-between items-center gap-3 text-xs">
                    <div className="flex items-center gap-2 font-medium">
                        <span className="text-white/60">© 2026 Fourway. Všechna práva vyhrazena.</span>
                        <div className="w-[1px] h-3 bg-white/60 rounded-full"/>
                        <Link className="text-white/60 hover:text-white duration-100" href="/docs/privacy">Ochrana údajů</Link>
                    </div>

                    <Link
                        href="https://kyberna.cz"
                        target="_blank"
                        rel="noopener noreferrer"
                        className="group inline-flex items-center font-semibold gap-1 px-3 py-1.5 rounded-full duration-100 border-white/60 border text-white/60 hover:text-white hover:border-white"
                    >
                        <span>Made by</span>
                        <StudentIcon size={16} weight="bold" />
                        <span>of</span>
                        <KybernaLogo
                            height="15"
                            width="15"
                        />
                    </Link>
                </div>
            </div>
        </footer>
    );
}