import Navbar from "@/components/navbar";
import Footer from "@/components/footer";

export default function RootLayout({children}: LayoutProps<"/">) {
    return (
        <>
            <Navbar />
            {children}
            <Footer/>
        </>
    );
}
