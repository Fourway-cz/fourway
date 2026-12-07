import OnSearchLinks from "@/components/onsearch-links";

export default function RootLayout({ children }: LayoutProps<"/">) {
    return (
        <>
            {children}
            <OnSearchLinks />
        </>
    );
}
