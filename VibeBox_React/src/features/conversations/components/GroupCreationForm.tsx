export interface SelectedGroupUser {
    id: string;
    displayName: string;
}

interface GroupCreationFormProps {
    groupName: string;
    selectedUsers: SelectedGroupUser[];
    isCreating: boolean;
    onGroupNameChange: (name: string) => void;
    onRemoveUser: (userId: string) => void;
    onCreate: () => void;
}

/** Group name and chosen participants; participants are picked from the user search below it. */
export function GroupCreationForm({
    groupName,
    selectedUsers,
    isCreating,
    onGroupNameChange,
    onRemoveUser,
    onCreate,
}: GroupCreationFormProps) {
    return (
        <div className="group-creation">
            <input
                type="text"
                value={groupName}
                onChange={(event) => onGroupNameChange(event.target.value)}
                placeholder="Group name"
                maxLength={200}
            />

            <p className="direct-messages-hint">Select at least two participants.</p>

            {selectedUsers.length > 0 && (
                <div className="group-selected-users">
                    {selectedUsers.map((user) => (
                        <button key={user.id} type="button" onClick={() => onRemoveUser(user.id)}>
                            {user.displayName} ×
                        </button>
                    ))}
                </div>
            )}

            <button
                type="button"
                disabled={isCreating || !groupName.trim() || selectedUsers.length < 2}
                onClick={onCreate}
            >
                {isCreating ? "Creating..." : "Create group"}
            </button>
        </div>
    );
}
