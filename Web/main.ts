import "@angular/compiler";
import { enableProdMode, Component, signal, ChangeDetectionStrategy } from "@angular/core";
import { bootstrapApplication } from "@angular/platform-browser";
import { FormsModule } from "@angular/forms";
import { DatePipe } from "@angular/common";
import { HubConnectionBuilder, LogLevel } from "@microsoft/signalr";
import { icons } from "lucide";
import { DomSanitizer } from "@angular/platform-browser";
import { inject } from "@angular/core";
import template from "./app.html";
import { ar } from "./ar";
import JsBarcode from "jsbarcode";
import QRCode from "qrcode";

type Row = Record<string, any>;
const today = (offset = 0) => {
  const d = new Date();
  d.setDate(d.getDate() + offset);
  return new Date(+d - d.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
};
@Component({
  selector: "app-root",
  imports: [FormsModule, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template,
})
class Portfolio {
  readonly app = "StockFlow";
  readonly accounts = [
    ["admin", "Admin"],
    ["sales", "Sales"],
    ["ops", "Operations"],
  ];
  readonly demo = "Portfolio!26";
  readonly me = signal<Row>({});
  readonly data = signal<Row>({});
  readonly err = signal("");
  readonly toast = signal("");
  readonly busy = signal(false);
  readonly live = signal(false);
  readonly arabic = signal(localStorage.getItem("locale") === "ar");
  readonly dark = signal(localStorage.getItem("dark") === "true");
  readonly page = signal("Overview");
  readonly modal = signal("");
  readonly revision = signal(0);
  readonly today = today;
  form: Row = {};
  selected: Row = {};
  search = "";
  loginName = "";
  pass = "";
  showLogin = false;
  private token = "";
  private seq = 0;
  private refreshing?: Promise<boolean>;
  private sanitizer = inject(DomSanitizer);
  private hub = new HubConnectionBuilder()
    .withUrl(location.origin + "/events", { accessTokenFactory: () => this.token })
    .configureLogging(LogLevel.None)
    .withAutomaticReconnect()
    .build();
  constructor() {
    this.appearance();
    this.hub.on("updated", () => void this.reload());
    this.hub.onreconnecting(() => this.live.set(false));
    this.hub.onclose(() => this.live.set(false));
    this.hub.onreconnected(() => {
      this.live.set(true);
      void this.reload();
    });
    void this.init();
  }
  async init() {
    if (!(await this.renew())) {
      await this.login(this.accounts[0][0], this.demo);
      return;
    }
    await this.connect();
  }
  async connect() {
    await this.reload();
    try {
      await this.hub.start();
      this.live.set(true);
    } catch {
      this.live.set(false);
    }
  }
  get db() {
    return this.data();
  }
  get role() {
    return this.me().role;
  }
  get ready() {
    return this.db.products != null;
  }
  get lang() {
    return this.arabic();
  }
  t(key: string) {
    return this.lang ? ar[key] || key : key;
  }
  appearance() {
    document.documentElement.dir = this.lang ? "rtl" : "ltr";
    document.documentElement.lang = this.lang ? "ar" : "en";
    document.documentElement.classList.toggle("dark", this.dark());
    localStorage.setItem("dark", String(this.dark()));
    localStorage.setItem("locale", this.lang ? "ar" : "en");
  }
  translate() {
    this.arabic.update((x) => !x);
    this.appearance();
  }
  theme() {
    this.dark.update((x) => !x);
    this.appearance();
  }
  icon(name: string) {
    const shapes = (icons as any)[name] || icons.Circle;
    const svg = shapes[2]
      .map(
        ([tag, a]: [string, Row]) =>
          "<" +
          tag +
          " " +
          Object.entries(a)
            .map(([k, v]) => k + '="' + v + '"')
            .join(" ") +
          "/>",
      )
      .join("");
    return this.sanitizer.bypassSecurityTrustHtml(
      '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">' +
        svg +
        "</svg>",
    );
  }
  money(n: number) {
    return "$" + Number(n || 0).toLocaleString("en-US", { maximumFractionDigits: 2 });
  }
  name(a: Row[], id: number) {
    return a?.find((x) => x.id === id)?.name || "—";
  }
  get title() {
    return this.t(this.page());
  }
  go(p: string) {
    this.page.set(p);
    this.search = "";
    this.category = "All";
    this.kind = "All";
    this.close();
    window.scrollTo({ top: 0, behavior: "smooth" });
  }
  open(modal: string, form: Row = {}, selected: Row = {}) {
    this.err.set("");
    this.selected = selected;
    this.form = { ...form };
    this.modal.set(modal);
  }
  close() {
    this.modal.set("");
    this.err.set("");
  }
  print() {
    window.print();
  }
  notify(m: string) {
    this.toast.set(m);
    setTimeout(() => {
      if (this.toast() === m) this.toast.set("");
    }, 3600);
  }
  async renew() {
    if (!this.refreshing)
      this.refreshing = this.session("refresh", {}).finally(() => (this.refreshing = undefined));
    return this.refreshing;
  }
  async session(path: string, body: Row) {
    try {
      const r = await fetch("/api/" + path, {
        method: "POST",
        headers: { "Content-Type": "application/json", "X-Portfolio": "demo" },
        body: JSON.stringify(body),
      });
      if (!r.ok) return false;
      const { token, ...profile } = await r.json();
      this.token = token;
      if (profile.id !== this.me().id) this.data.set({});
      this.me.set(profile);
      return true;
    } catch {
      return false;
    }
  }
  async login(loginName: string, password: string) {
    if (this.busy()) return;
    this.busy.set(true);
    this.err.set("");
    try {
      if (!(await this.session("login", { loginName, password }))) {
        this.err.set("Sign in failed");
        return;
      }
      await this.hub.stop();
      this.data.set({});
      this.pass = "";
      this.showLogin = false;
      this.go("Overview");
      await this.connect();
    } finally {
      this.busy.set(false);
    }
  }
  async logout() {
    await this.hub.stop();
    this.seq++;
    this.token = "";
    this.data.set({});
    this.me.set({});
    this.close();
    this.showLogin = true;
    await fetch("/api/logout", { method: "POST", headers: { "X-Portfolio": "demo" } });
    this.revision.update((x) => x + 1);
  }
  async request(path: string, body?: Row, retry = true): Promise<any> {
    const response = await fetch("/api/" + path, {
      method: body ? "POST" : "GET",
      body: body ? JSON.stringify(body) : undefined,
      headers: {
        Authorization: "Bearer " + this.token,
        "Content-Type": "application/json",
        "X-Portfolio": "demo",
      },
    });
    if (response.status === 401 && retry && (await this.renew())) return this.request(path, body, false);
    if (!response.ok)
      throw Error(
        (await response.json().catch(() => ({}))).error || "Could not save. Check your input.",
      );
    return response.json();
  }
  async reload() {
    const id = ++this.seq;
    try {
      const next = await this.request("workspace");
      if (id === this.seq) this.data.set(next);
    } catch (e: any) {
      this.err.set(e.message);
    }
  }
  async send(body: Row = this.form) {
    if (this.busy()) return false;
    this.busy.set(true);
    this.err.set("");
    try {
      await this.request("commands", body);
      this.close();
      if ("resetSim" in this) (this as any).resetSim();
      await this.reload();
      this.notify("Saved");
      return true;
    } catch (e: any) {
      this.err.set(e.message);
      return false;
    } finally {
      this.busy.set(false);
    }
  }
  get sales() {
    return this.role !== "Operations";
  }
  get ops() {
    return this.role !== "Sales";
  }
  get admin() {
    return this.role === "Admin";
  }
  get nav() {
    return [
      ["Overview", "LayoutDashboard"],
      ["Simulator", "Waypoints"],
      ["Products", "Package"],
      ["Warehouses", "Warehouse"],
      ["Invoices", "ReceiptText"],
      ["Contacts", "Contact"],
      ["Reports", "ChartNoAxesCombined"],
      ...(this.admin
        ? [
            ["Team", "Users"],
            ["Audit log", "History"],
          ]
        : []),
    ];
  }
  warehouse = 0;
  period = 7;
  kind = "All";
  category = "All";
  focus = 0;
  skuURL = "";
  codeURL = "";
  get items(): Row[] {
    return this.db.products;
  }
  get hubs(): Row[] {
    return this.db.warehouses;
  }
  get invoices(): Row[] {
    return this.db.invoices.filter(
      (v: Row) =>
        !this.warehouse || v.warehouseId === this.warehouse || v.destination === this.warehouse,
    );
  }
  get categories() {
    return ["All", ...Array.from(new Set(this.items.map((x) => x.category)))];
  }
  product(id: number) {
    return this.items.find((p) => p.id === id)!;
  }
  get matched() {
    return this.items.filter(
      (x) =>
        (this.category === "All" || x.category === this.category) &&
        [x.name, x.sku, x.category].join(" ").toLowerCase().includes(this.search.toLowerCase()),
    );
  }
  get bills() {
    return this.invoices.filter(
      (v) =>
        (this.kind === "All" || this.kind === v.kind) &&
        [v.id, this.name(this.items, v.productId), this.name(this.db.contacts, v.contactId)]
          .join(" ")
          .toLowerCase()
          .includes(this.search.toLowerCase()),
    );
  }
  qty(id: number, w = this.warehouse): number {
    return this.db.balances.reduce(
      (s: number, b: Row) =>
        s + ((!w || w === b.warehouseId) && (!id || b.productId === id) ? b.units : 0),
      0,
    );
  }
  get low(): Row[] {
    return this.db.balances.filter(
      (b: Row) =>
        (!this.warehouse || b.warehouseId === this.warehouse) &&
        b.units <= this.items.find((p) => p.id === b.productId)!.minimum,
    );
  }
  get value() {
    return this.items.reduce((s, p) => s + this.qty(p.id) * p.cost, 0);
  }
  get current() {
    return this.invoices.filter(
      (v) => new Date(v.created + "Z") >= new Date(today(1 - this.period) + "T00:00:00"),
    );
  }
  isSale(v: Row) {
    return (
      v.kind === "Sale" ||
      (v.kind === "Return" && this.db.invoices.find((x: Row) => x.id === v.original)?.kind === "Sale")
    );
  }
  get revenue() {
    return this.current.reduce((s, v) => s + (this.isSale(v) ? v.total : 0), 0);
  }
  get profit() {
    return this.current.reduce((s, v) => s + v.profit, 0);
  }
  get kpis() {
    return [
      ["Inventory value", this.money(this.value), "Boxes", this.qty(0) + " " + this.t("units")],
      [
        "Net sales",
        this.money(this.revenue),
        "TrendingUp",
        this.current.filter((x) => x.kind === "Sale").length + " " + this.t("sales"),
      ],
      ["Gross profit", this.money(this.profit), "Wallet", this.t("After returns")],
      ["Low stock", this.low.length, "TriangleAlert", this.t("Product locations")],
    ];
  }
  get plot() {
    const rows = this.current;
    const days = Array.from({ length: this.period }, (_, i) => {
      const date = today(i + 1 - this.period);
      const group = rows.filter((v) => new Date(v.created + "Z").toLocaleDateString("sv-SE") === date);
      return {
        date,
        sales: group.reduce((s, v) => s + (this.isSale(v) ? v.total : 0), 0),
        profit: group.reduce((s, v) => s + v.profit, 0),
      };
    });
    const max = Math.max(1, ...days.flatMap((d) => [d.sales, d.profit])),
      min = Math.min(0, ...days.flatMap((d) => [d.sales, d.profit]));
    return days.map((d, i) => ({
      ...d,
      x: 10 + (580 * i) / (days.length - 1),
      a: 180 - ((d.sales - min) * 160) / (max - min),
      b: 180 - ((d.profit - min) * 160) / (max - min),
    }));
  }
  line(points: Row[], key: string) {
    return points.map((p, i) => (i ? "L" : "M") + p.x + "," + p[key]).join(" ");
  }
  start(action: string, p = this.items[0], w = this.warehouse || this.hubs[0].id) {
    this.open(action, {
      action,
      warehouseId: w,
      productId: p.id,
      destination: this.hubs.find((h) => h.id !== w)?.id,
      units: 1,
      paid: 0,
      contactId: this.db.contacts.find(
        (z: Row) => z.kind === (action === "Sale" ? "Customer" : "Supplier"),
      )?.id,
    });
  }
  get chosen() {
    return this.items.find((p) => p.id === this.form.productId)!;
  }
  get due() {
    return this.form.units * (this.form.action === "Sale" ? this.chosen.price : this.chosen.cost);
  }
  get preview() {
    return (
      this.qty(this.form.productId, this.form.warehouseId) +
      (this.form.action === "Purchase" ? 1 : -1) * this.form.units
    );
  }
  async label(p: Row) {
    const canvas = document.createElement("canvas");
    JsBarcode(canvas, p.sku, { format: "CODE128", height: 55, width: 2 });
    this.codeURL = canvas.toDataURL();
    this.skuURL = await QRCode.toDataURL(p.sku);
    this.open("Product label", {}, p);
  }
  async export() {
    const { default: Excel } = await import("exceljs");
    const book = new Excel.Workbook();
    const sheet = book.addWorksheet("Ledger");
    sheet.addRow([
      "Invoice",
      "Date",
      "Kind",
      "Location",
      "Product",
      "Units",
      "Total USD",
      "Paid",
      "Profit",
    ]);
    for (const v of this.page() === "Reports" ? this.current : this.bills)
      sheet.addRow([
        v.id,
        v.created,
        v.kind,
        this.name(this.hubs, v.warehouseId),
        this.name(this.items, v.productId),
        v.units,
        v.total,
        v.paid,
        v.profit,
      ]);
    const stock = book.addWorksheet("Stock");
    stock.addRow(["SKU", "Product", "Units", "Cost USD", "Price USD"]);
    this.items.forEach((p) => stock.addRow([p.sku, p.name, this.qty(p.id), p.cost, p.price]));
    for (const s of [sheet, stock]) {
      s.columns.forEach((c) => (c.width = 23));
      s.getRow(1).font = { bold: true };
      s.views = [{ state: "frozen", ySplit: 1 }];
    }
    const a = document.createElement("a");
    a.href = URL.createObjectURL(new Blob([(await book.xlsx.writeBuffer()) as BlobPart]));
    a.download = "StockFlow-" + today() + ".xlsx";
    a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 3000);
  }
  simProduct = 1;
  origin = 1;
  dest = 2;
  batch = 8;
  progress = signal(0);
  crates = Array.from({ length: 24 }, (_, i) => i + 1);
  get canSim() {
    return (
      this.origin !== this.dest && this.qty(this.simProduct, this.origin) >= this.batch && this.batch > 0
    );
  }
  moved() {
    return Math.floor((this.batch * this.progress()) / 100);
  }
  private frame = 0;
  resetSim(change = true) {
    cancelAnimationFrame(this.frame);
    this.progress.set(0);
    if (change) this.batch = Math.max(1, Math.min(8, this.qty(this.simProduct, this.origin)));
  }
  play() {
    this.resetSim(false);
    const start = performance.now();
    const tick = (now: number) => {
      this.progress.set(Math.min(100, Math.max(0, (now - start) / 24)));
      if (this.progress() < 100) this.frame = requestAnimationFrame(tick);
    };
    this.frame = requestAnimationFrame(tick);
  }
}
enableProdMode();
bootstrapApplication(Portfolio).catch(console.error);
