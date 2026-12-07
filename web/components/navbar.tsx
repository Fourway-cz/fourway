"use client";

import Link from "next/link";
import { useEffect, useRef, useState } from "react";
import {
    NavigationMenu,
    NavigationMenuContent,
    NavigationMenuItem,
    NavigationMenuLink,
    NavigationMenuList,
    NavigationMenuTrigger,
    navigationMenuTriggerStyle,
} from "@/components/ui/navigation-menu";
import { cn } from "cn";
import Logo from "@/components/logo";

type GradientStop = { offset: number; color: string };
type ThemeSegment = { start: number; end: number; theme: "light" | "dark" };

const projekt = [
    {
        title: "O projektu",
        href: "/project/about",
        description: "Jak a proč to děláme?"
    },
    {
        title: "Blog",
        href: "/project/about",
        description: "Zůstaň v obraze! Sleduj cestu Fourwaye, co se nám daří a co ne."
    },
];

export default function Navbar() {
    const navbarRef = useRef<HTMLElement>(null);
    const logoRef = useRef<HTMLSpanElement>(null);
    const [appearance, setAppearance] = useState({
        theme: "light" as "light" | "dark",
        backgroundImage: "linear-gradient(to bottom, white, white)",
        foregroundImage: "linear-gradient(to bottom, var(--primary), var(--primary))",
        logoStops: [{ offset: 0, color: "var(--primary)" }, { offset: 100, color: "var(--primary)" }],
    });

    useEffect(() => {
        let frame = 0;

        const updateTheme = () => {
            cancelAnimationFrame(frame);
            frame = requestAnimationFrame(() => {
                const navbarHeight = navbarRef.current?.getBoundingClientRect().height ?? 0;
                const probeY = navbarHeight / 2;
                const darkSections = Array.from(
                    document.querySelectorAll<HTMLElement>('[data-navbar-theme="dark"]')
                ).map((section) => section.getBoundingClientRect());

                const boundaries = Array.from(new Set<number>([
                    0,
                    navbarHeight,
                    ...darkSections.flatMap(({ top, bottom }) => [
                        Math.max(0, Math.min(navbarHeight, top)),
                        Math.max(0, Math.min(navbarHeight, bottom)),
                    ]),
                ])).sort((a, b) => a - b);
                const segments: ThemeSegment[] = [];
                let nextTheme: "light" | "dark" = "light";

                for (let index = 0; index < boundaries.length - 1; index++) {
                    const start = boundaries[index];
                    const end = boundaries[index + 1];
                    const midpoint = (start + end) / 2;
                    const isDark = darkSections.some(({ top, bottom }) => top <= midpoint && bottom > midpoint);

                    if (start <= probeY && end > probeY) {
                        nextTheme = isDark ? "dark" : "light";
                    }

                    segments.push({ start, end, theme: isDark ? "dark" : "light" });
                }

                const toCssColor = (theme: "light" | "dark") =>
                    theme === "dark" ? "var(--primary)" : "white";
                const backgroundStops = segments.flatMap(({ start, end, theme }) => [
                    `${toCssColor(theme)} ${start}px`,
                    `${toCssColor(theme)} ${end}px`,
                ]);
                const foregroundStops = segments.flatMap(({ start, end, theme }) => [
                    `${theme === "dark" ? "white" : "var(--primary)"} ${start}px`,
                    `${theme === "dark" ? "white" : "var(--primary)"} ${end}px`,
                ]);
                const logoRect = logoRef.current?.getBoundingClientRect();
                const logoTop = logoRect?.top ?? 0;
                const logoHeight = logoRect?.height ?? 1;
                const logoGradientStops: GradientStop[] = [];

                for (const segment of segments) {
                    const start = Math.max(logoTop, segment.start);
                    const end = Math.min(logoTop + logoHeight, segment.end);
                    if (end <= start) continue;

                    const color = segment.theme === "dark" ? "white" : "var(--primary)";
                    const startOffset = ((start - logoTop) / logoHeight) * 100;
                    const endOffset = ((end - logoTop) / logoHeight) * 100;
                    if (logoGradientStops.length === 0) {
                        logoGradientStops.push({ offset: startOffset, color });
                    } else if (logoGradientStops[logoGradientStops.length - 1].offset === startOffset) {
                        logoGradientStops.push({ offset: startOffset, color });
                    }
                    logoGradientStops.push({ offset: endOffset, color });
                }

                if (logoGradientStops.length === 0) {
                    logoGradientStops.push(
                        { offset: 0, color: nextTheme === "dark" ? "white" : "var(--primary)" },
                        { offset: 100, color: nextTheme === "dark" ? "white" : "var(--primary)" }
                    );
                } else {
                    if (logoGradientStops[0].offset > 0) {
                        logoGradientStops.unshift({ offset: 0, color: logoGradientStops[0].color });
                    }
                    if (logoGradientStops[logoGradientStops.length - 1].offset < 100) {
                        const lastColor = logoGradientStops[logoGradientStops.length - 1].color;
                        logoGradientStops.push({ offset: 100, color: lastColor });
                    }
                }

                const backgroundImage = `linear-gradient(to bottom, ${backgroundStops.join(", ")})`;
                const foregroundImage = `linear-gradient(to bottom, ${foregroundStops.join(", ")})`;
                setAppearance((current) =>
                    current.theme === nextTheme &&
                    current.backgroundImage === backgroundImage &&
                    current.foregroundImage === foregroundImage &&
                    JSON.stringify(current.logoStops) === JSON.stringify(logoGradientStops)
                        ? current
                        : {
                            theme: nextTheme,
                            backgroundImage,
                            foregroundImage,
                            logoStops: logoGradientStops,
                        }
                );
            });
        };

        updateTheme();
        window.addEventListener("scroll", updateTheme, { passive: true });
        window.addEventListener("resize", updateTheme);

        return () => {
            cancelAnimationFrame(frame);
            window.removeEventListener("scroll", updateTheme);
            window.removeEventListener("resize", updateTheme);
        };
    }, []);

    return (
        <nav
            ref={navbarRef}
            style={{ backgroundImage: appearance.backgroundImage }}
            className={cn(
                "w-full fixed top-0 z-1000",
                appearance.theme === "dark" ? "text-white" : "text-primary"
            )}
        >
            <div className="max-w-7xl mx-auto px-5 py-6 w-full flex justify-between items-center">
                <Link href="/" className="flex items-center">
                    <span ref={logoRef} className="block leading-none">
                        <Logo className="block h-7 w-auto" gradientStops={appearance.logoStops} />
                    </span>
                </Link>
                <NavigationMenu>
                    <NavigationMenuList>
                        <NavigationMenuItem>
                            <NavigationMenuTrigger className="hover:opacity-80">
                                <span
                                    className="bg-clip-text text-transparent"
                                    style={{
                                        backgroundImage: appearance.foregroundImage,
                                        backgroundAttachment: "fixed",
                                        backgroundSize: "100vw 100vh",
                                        backgroundPosition: "center top",
                                    }}
                                >
                                    Projekt
                                </span>
                            </NavigationMenuTrigger>
                            <NavigationMenuContent className="p-2">
                                <ul className="w-96 space-y-1">
                                    {projekt.map((item) => (
                                        <ListItem key={item.title} {...item} />
                                    ))}
                                </ul>
                            </NavigationMenuContent>
                        </NavigationMenuItem>
                        <NavigationMenuItem>
                            <NavigationMenuLink
                                className={cn(navigationMenuTriggerStyle(), "hover:opacity-80")}
                                render={
                                    <Link href="/coverage">
                                        <span
                                            className="bg-clip-text text-transparent"
                                            style={{
                                                backgroundImage: appearance.foregroundImage,
                                                backgroundAttachment: "fixed",
                                                backgroundSize: "100vw 100vh",
                                                backgroundPosition: "center top",
                                            }}
                                        >
                                            Pokrytí
                                        </span>
                                    </Link>
                                }
                            />
                        </NavigationMenuItem>
                    </NavigationMenuList>
                </NavigationMenu>
            </div>
        </nav>
    );
}

function ListItem({title, description, href}: { title: string; description: string; href: string }) {
    return (
        <li>
            <NavigationMenuLink
                render={<Link href={href} />}
                className="block rounded-lg px-3 py-2 transition-colors hover:bg-accent"
            >
                <div className="text font-semibold leading-tight mb-1">{title}</div>
                <p className="line-clamp-2 text-sm text-muted-foreground leading-tight">{description}</p>
            </NavigationMenuLink>
        </li>
    );
}