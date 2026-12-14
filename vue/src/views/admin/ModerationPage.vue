<template>
    <v-card border>
        <v-card-title class="d-flex align-center flex-wrap ga-3 text-body-1">
            Moderation log
            <v-btn variant="text" size="small" href="/moderation" target="_blank" append-icon="mdi-open-in-new">
                Public page
            </v-btn>
            <v-spacer />
            <v-select v-model="kind" :items="kindOptions" label="Type" style="max-width: 200px" @update:model-value="load" />
            <v-text-field
                v-model="search"
                label="Search"
                prepend-inner-icon="mdi-magnify"
                style="max-width: 240px"
                @keyup.enter="load"
            />
            <v-btn variant="tonal" :loading="loading" @click="load">Search</v-btn>
            <v-switch v-model="showHidden" label="Show hidden" color="primary" density="compact" hide-details />
            <v-btn variant="tonal" prepend-icon="mdi-message-minus" to="/admin/moderation/remove">Remove messages</v-btn>
            <v-btn variant="tonal" prepend-icon="mdi-import" @click="openImport">Import from list</v-btn>
            <v-btn color="primary" prepend-icon="mdi-plus" @click="openCreate">Log an action</v-btn>
        </v-card-title>

        <v-data-table
            :headers="headers"
            :items="visibleActions"
            :row-props="rowProps"
            :loading="loading"
            item-value="id"
            :items-per-page="25"
            show-expand
        >
            <template #[`item.occurredAt`]="{ item }">{{ when(item.occurredAt) }}</template>
            <template #[`item.action`]="{ item }">
                <InlineText class="wrap" :text="item.action" />
                <div class="text-caption text-medium-emphasis">{{ kindLabel(item.kind) }} · {{ sourceLabel(item.source) }}</div>
                <div v-if="item.hiddenAt" class="text-caption text-warning">
                    Hidden from the public log by {{ item.hiddenBy }} on {{ when(item.hiddenAt) }}
                </div>
            </template>
            <template #[`item.reason`]="{ item }">
                <InlineText class="wrap" :text="item.reason" />
            </template>
            <template #[`item.actions`]="{ item }">
                <div class="d-flex ga-1 justify-end">
                    <v-btn size="small" variant="text" icon="mdi-pencil" aria-label="Edit" @click="openEdit(item)" />
                    <v-btn
                        v-if="item.hiddenAt"
                        size="small"
                        variant="text"
                        icon="mdi-eye"
                        aria-label="Unhide"
                        v-tooltip="'Show on the public log again'"
                        :loading="busy && target?.id === item.id"
                        @click="unhide(item)"
                    />
                    <v-btn
                        v-else
                        size="small"
                        variant="text"
                        icon="mdi-eye-off"
                        aria-label="Hide"
                        v-tooltip="'Hide from the public log'"
                        @click="confirmHide(item)"
                    />
                </div>
            </template>
            <template #[`item.data-table-expand`]="{ item, internalItem, isExpanded, toggleExpand }">
                <v-btn
                    v-if="item.removedMessageText !== null"
                    size="small"
                    variant="text"
                    :icon="isExpanded(internalItem) ? 'mdi-chevron-up' : 'mdi-message-text'"
                    aria-label="Removed message"
                    v-tooltip="'Removed message'"
                    @click="toggleExpand(internalItem)"
                />
            </template>
            <template #expanded-row="{ columns, item }">
                <tr>
                    <td :colspan="columns.length" class="py-3">
                        <div class="text-caption text-medium-emphasis mb-1">Removed message (admins only)</div>
                        <div class="wrap removed">{{ item.removedMessageText || "(no text)" }}</div>
                    </td>
                </tr>
            </template>
            <template #no-data>
                <div class="py-8 text-center text-medium-emphasis">Nothing logged.</div>
            </template>
        </v-data-table>
    </v-card>

    <v-dialog v-model="editing" max-width="560">
        <v-card>
            <v-card-title>{{ target ? "Edit entry" : "Log an action" }}</v-card-title>
            <v-card-text class="d-flex flex-column ga-4">
                <v-text-field v-model="form.action" label="What was done" />
                <v-textarea v-model="form.reason" label="Reason" rows="2" auto-grow />
                <v-text-field v-model="form.occurredAt" label="When" type="datetime-local" />
            </v-card-text>
            <v-card-actions>
                <v-spacer />
                <v-btn variant="text" @click="editing = false">Cancel</v-btn>
                <v-btn color="primary" :loading="busy" :disabled="!form.action.trim()" @click="save">Save</v-btn>
            </v-card-actions>
        </v-card>
    </v-dialog>

    <v-dialog v-model="importing" max-width="1000" :fullscreen="smAndDown" scrollable>
        <v-card>
            <v-card-title>Import from administrative-actions.md</v-card-title>
            <v-card-subtitle v-if="preview">
                {{ preview.listRows }} rows · {{ preview.alreadyLogged }} already in the log
            </v-card-subtitle>
            <v-card-text class="pa-0">
                <div v-if="!preview" class="py-8 text-center">
                    <v-progress-circular indeterminate color="primary" />
                </div>
                <div v-else-if="importRows.length === 0" class="py-8 text-center text-medium-emphasis">
                    Nothing new in the list.
                </div>
                <v-table v-else-if="!smAndDown">
                    <thead>
                        <tr>
                            <th></th>
                            <th>When</th>
                            <th>Action</th>
                            <th>Reason</th>
                            <th>Administrator</th>
                            <th>Change</th>
                        </tr>
                    </thead>
                    <tbody>
                        <tr v-for="row in importRows" :key="row.key" class="import-row">
                            <td>
                                <v-checkbox-btn
                                    v-model="selectedKeys"
                                    :value="row.key"
                                    color="primary"
                                    :aria-label="row.existing ? 'Update this entry' : 'Add this entry'"
                                />
                            </td>
                            <td class="text-no-wrap">
                                <div v-if="row.was.occurredAt" class="replaced">{{ when(row.was.occurredAt) }}</div>
                                {{ when(row.occurredAt) }}
                            </td>
                            <td>
                                <div v-if="row.was.action" class="wrap replaced"><InlineText :text="row.was.action" /></div>
                                <div class="wrap"><InlineText :text="row.action" /></div>
                                <div class="text-caption text-medium-emphasis">{{ kindLabel(row.kind) }}</div>
                            </td>
                            <td>
                                <div v-if="row.was.reason" class="wrap replaced"><InlineText :text="row.was.reason" /></div>
                                <div class="wrap"><InlineText :text="row.reason" /></div>
                            </td>
                            <td>
                                <div v-if="row.was.administrator" class="replaced">{{ row.was.administrator }}</div>
                                {{ row.administrator }}
                            </td>
                            <td>
                                <v-chip size="small" variant="tonal" :color="row.existing ? 'warning' : 'success'">
                                    {{ row.existing ? "Changed" : "New" }}
                                </v-chip>
                            </td>
                        </tr>
                    </tbody>
                </v-table>
                <div v-else>
                    <label v-for="row in importRows" :key="row.key" class="import-card d-flex ga-2 px-4 py-3">
                        <v-checkbox-btn v-model="selectedKeys" :value="row.key" color="primary" class="flex-0-0" />
                        <div class="import-card-body d-flex flex-column ga-1">
                            <div class="d-flex flex-wrap align-center ga-2 text-caption text-medium-emphasis">
                                <v-chip size="small" variant="tonal" :color="row.existing ? 'warning' : 'success'">
                                    {{ row.existing ? "Changed" : "New" }}
                                </v-chip>
                                <span v-if="row.was.occurredAt" class="replaced">{{ when(row.was.occurredAt) }}</span>
                                <span>{{ when(row.occurredAt) }}</span>
                            </div>
                            <div>
                                <div v-if="row.was.action" class="wrap replaced"><InlineText :text="row.was.action" /></div>
                                <div class="wrap font-weight-medium"><InlineText :text="row.action" /></div>
                                <div class="text-caption text-medium-emphasis">{{ kindLabel(row.kind) }}</div>
                            </div>
                            <div>
                                <div v-if="row.was.reason" class="wrap replaced"><InlineText :text="row.was.reason" /></div>
                                <div class="wrap"><InlineText :text="row.reason" /></div>
                            </div>
                            <div class="text-body-2">
                                <span v-if="row.was.administrator" class="replaced">{{ row.was.administrator }}</span>
                                {{ row.administrator }}
                            </div>
                        </div>
                    </label>
                </div>
            </v-card-text>
            <v-card-actions>
                <span v-if="importRows.length" class="text-caption text-medium-emphasis ml-2">
                    {{ selectedKeys.length }} of {{ importRows.length }} selected
                </span>
                <v-spacer />
                <v-btn variant="text" @click="importing = false">Cancel</v-btn>
                <v-btn
                    v-if="importRows.length"
                    color="primary"
                    :loading="busy"
                    :disabled="selectedKeys.length === 0"
                    @click="runImport"
                >
                    {{ importLabel }}
                </v-btn>
            </v-card-actions>
        </v-card>
    </v-dialog>

    <v-dialog v-model="hiding" max-width="420">
        <v-card>
            <v-card-title>Hide this entry?</v-card-title>
            <v-card-text class="text-medium-emphasis">
                It comes off the public log but stays here, and you can unhide it later.
            </v-card-text>
            <v-card-actions>
                <v-spacer />
                <v-btn variant="text" @click="hiding = false">Cancel</v-btn>
                <v-btn color="warning" :loading="busy" @click="hide">Hide</v-btn>
            </v-card-actions>
        </v-card>
    </v-dialog>
</template>

<script setup lang="ts">
import { computed, onMounted, reactive, ref } from "vue";
import { useDisplay } from "vuetify";
import {
    api,
    errorMessage,
    ModerationAction,
    ModerationImportChange,
    ModerationImportPreview,
    ModerationKinds,
} from "@/api/admin";
import { useNotice } from "@/composables/useNotice";
import { when } from "@/composables/useFormat";
import InlineText from "@/components/InlineText.vue";

const { notify } = useNotice();
const { smAndDown } = useDisplay();

const headers = [
    { title: "When", key: "occurredAt", minWidth: "140px" },
    { title: "Action", key: "action", sortable: false, minWidth: "220px" },
    { title: "Reason", key: "reason", sortable: false, minWidth: "180px" },
    { title: "Administrator", key: "administrator" },
    { title: "", key: "actions", sortable: false, align: "end" as const },
    { title: "", key: "data-table-expand" },
];

const kindLabels: Record<string, string> = {
    RemovedMessage: "Removed message",
    Deactivated: "Deactivated",
    ChannelBan: "Channel ban",
    ChannelBanLifted: "Ban lifted",
    Other: "Other",
};

const sourceLabels: Record<string, string> = {
    Slack: "from Slack",
    Admin: "from the admin panel",
    Imported: "imported from the list",
};

const kindOptions = [{ title: "All", value: "" }, ...ModerationKinds.map((k) => ({ title: kindLabels[k], value: k }))];

const actions = ref<ModerationAction[]>([]);
const kind = ref("");
const search = ref("");
const loading = ref(false);
const busy = ref(false);
const editing = ref(false);
const hiding = ref(false);
const showHidden = ref(false);
const target = ref<ModerationAction | null>(null);
const form = reactive({ action: "", reason: "", occurredAt: "" });
const importing = ref(false);
const preview = ref<ModerationImportPreview | null>(null);
const selectedKeys = ref<string[]>([]);

const visibleActions = computed(() =>
    showHidden.value ? actions.value : actions.value.filter((action) => !action.hiddenAt),
);

const importRows = computed(() =>
    (preview.value?.changes ?? []).map((change) => ({
        ...change,
        was: {
            occurredAt: previous(change, "occurredAt"),
            action: previous(change, "action"),
            reason: previous(change, "reason"),
            administrator: previous(change, "administrator"),
        },
    })),
);

const importLabel = computed(() => {
    const selected = importRows.value.filter((row) => selectedKeys.value.includes(row.key));
    const added = selected.filter((row) => !row.existing).length;
    const updated = selected.length - added;
    const entries = (amount: number) => `${amount} ${amount === 1 ? "entry" : "entries"}`;
    if (added && updated) {
        return `Add ${added}, update ${updated}`;
    }
    return updated ? `Update ${entries(updated)}` : added ? `Add ${entries(added)}` : "Nothing selected";
});

function rowProps({ item }: { item: ModerationAction }) {
    return item.hiddenAt ? { class: "hidden-entry" } : {};
}

function kindLabel(value: string): string {
    return kindLabels[value] ?? value;
}

function sourceLabel(value: string): string {
    return sourceLabels[value] ?? value;
}

function localInput(value: Date): string {
    const offset = value.getTimezoneOffset() * 60_000;
    return new Date(value.getTime() - offset).toISOString().slice(0, 16);
}

async function load() {
    loading.value = true;
    try {
        actions.value = await api.moderation(kind.value, search.value);
    } catch (failure) {
        notify(errorMessage(failure, "Could not load the moderation log."), "error");
    } finally {
        loading.value = false;
    }
}

function openCreate() {
    target.value = null;
    Object.assign(form, { action: "", reason: "", occurredAt: localInput(new Date()) });
    editing.value = true;
}

function openEdit(action: ModerationAction) {
    target.value = action;
    Object.assign(form, {
        action: action.action,
        reason: action.reason,
        occurredAt: localInput(new Date(action.occurredAt)),
    });
    editing.value = true;
}

async function save() {
    busy.value = true;
    const input = {
        action: form.action.trim(),
        reason: form.reason.trim(),
        occurredAt: form.occurredAt ? new Date(form.occurredAt).toISOString() : null,
    };
    try {
        actions.value = target.value
            ? await api.updateModeration(target.value.id, input)
            : await api.createModeration(input);
        notify(target.value ? "Entry updated." : "Action logged.");
        editing.value = false;
    } catch (failure) {
        notify(errorMessage(failure, "Could not save the entry."), "error");
    } finally {
        busy.value = false;
    }
}

type ImportField = "occurredAt" | "action" | "reason" | "administrator";

function previous(change: ModerationImportChange, field: ImportField): string | null {
    return change.existing && change.existing[field] !== change[field] ? change.existing[field] : null;
}

async function openImport() {
    preview.value = null;
    selectedKeys.value = [];
    importing.value = true;
    try {
        preview.value = await api.moderationImportPreview();
        selectedKeys.value = preview.value.changes.filter((change) => !change.existing).map((change) => change.key);
    } catch (failure) {
        notify(errorMessage(failure, "Could not read the list."), "error");
        importing.value = false;
    }
}

async function runImport() {
    busy.value = true;
    try {
        actions.value = await api.importModeration(selectedKeys.value);
        notify("List imported.");
        importing.value = false;
    } catch (failure) {
        notify(errorMessage(failure, "Could not import the list."), "error");
    } finally {
        busy.value = false;
    }
}

function confirmHide(action: ModerationAction) {
    target.value = action;
    hiding.value = true;
}

async function setHidden(action: ModerationAction, hidden: boolean) {
    target.value = action;
    busy.value = true;
    try {
        actions.value = await api.hideModeration(action.id, hidden);
        notify(hidden ? "Hidden from the public log." : "Back on the public log.");
        hiding.value = false;
    } catch (failure) {
        notify(errorMessage(failure, "Could not update the entry."), "error");
    } finally {
        busy.value = false;
    }
}

async function hide() {
    if (target.value) {
        await setHidden(target.value, true);
    }
}

async function unhide(action: ModerationAction) {
    await setHidden(action, false);
}

onMounted(load);
</script>

<style scoped>
.wrap {
    white-space: pre-wrap;
    overflow-wrap: anywhere;
}

:deep(.hidden-entry) {
    opacity: 0.6;
}

.replaced {
    text-decoration: line-through;
    opacity: 0.6;
}

.import-row td {
    vertical-align: top;
    padding-top: 10px !important;
    padding-bottom: 10px !important;
}

.import-card-body {
    flex: 1 1 0;
    min-width: 0;
}

.import-card + .import-card {
    border-top: 1px solid rgba(var(--v-border-color), var(--v-border-opacity));
}

.removed {
    font-family: monospace;
    font-size: 0.85rem;
}
</style>
