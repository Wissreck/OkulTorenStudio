#include "canvas/CanvasCommands.hpp"
#include "canvas/CanvasScene.hpp"

namespace OkulToren {

AddElementCommand::AddElementCommand(CanvasScene* scene, const CanvasElementData& element, const QString& label)
    : QUndoCommand(label), m_scene(scene), m_element(element) {
    if (m_element.id.isEmpty()) {
        m_element.id = CanvasElementData::createId();
    }
}

void AddElementCommand::undo() {
    if (m_scene) {
        m_scene->removeElementByIdDirect(m_element.id);
    }
}

void AddElementCommand::redo() {
    if (m_scene) {
        m_scene->addElementDirect(m_element, true);
    }
}

RemoveElementsCommand::RemoveElementsCommand(CanvasScene* scene, const QVector<CanvasElementData>& elements, const QString& label)
    : QUndoCommand(label), m_scene(scene), m_elements(elements) {}

void RemoveElementsCommand::undo() {
    if (!m_scene) return;
    for (const auto& el : m_elements) {
        m_scene->addElementDirect(el, false);
    }
}

void RemoveElementsCommand::redo() {
    if (!m_scene) return;
    for (const auto& el : m_elements) {
        m_scene->removeElementByIdDirect(el.id);
    }
}

ModifyElementCommand::ModifyElementCommand(
    CanvasScene* scene,
    const CanvasElementData& before,
    const CanvasElementData& after,
    const QString& label)
    : QUndoCommand(label), m_scene(scene), m_before(before), m_after(after) {}

void ModifyElementCommand::undo() {
    if (m_scene) {
        m_scene->updateElementDirect(m_before);
    }
}

void ModifyElementCommand::redo() {
    if (m_scene) {
        m_scene->updateElementDirect(m_after);
    }
}

ReplaceElementListCommand::ReplaceElementListCommand(
    CanvasScene* scene,
    const QVector<CanvasElementData>& before,
    const QVector<CanvasElementData>& after,
    const QString& label)
    : QUndoCommand(label), m_scene(scene), m_before(before), m_after(after) {}

void ReplaceElementListCommand::undo() {
    if (m_scene) {
        m_scene->replaceAllElementsDirect(m_before);
    }
}

void ReplaceElementListCommand::redo() {
    if (m_scene) {
        m_scene->replaceAllElementsDirect(m_after);
    }
}

ChangeBackgroundCommand::ChangeBackgroundCommand(
    CanvasScene* scene,
    const BackgroundStyle& before,
    const BackgroundStyle& after)
    : QUndoCommand(QStringLiteral("Arka Plan Değiştir")), m_scene(scene), m_before(before), m_after(after) {}

void ChangeBackgroundCommand::undo() {
    if (m_scene) {
        m_scene->applyBackgroundDirect(m_before);
    }
}

void ChangeBackgroundCommand::redo() {
    if (m_scene) {
        m_scene->applyBackgroundDirect(m_after);
    }
}

} // namespace OkulToren
