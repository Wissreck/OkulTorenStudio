#pragma once

#include "petition/PetitionModels.hpp"

#include <QDoubleSpinBox>
#include <QFontComboBox>
#include <QFormLayout>
#include <QHash>
#include <QLineEdit>
#include <QListWidget>
#include <QPlainTextEdit>
#include <QSpinBox>
#include <QVector>
#include <QWidget>

namespace OkulToren {

class PetitionPreviewWidget : public QWidget {
    Q_OBJECT
public:
    explicit PetitionPreviewWidget(QWidget* parent = nullptr);

    void setResolvedPetition(const PetitionTemplate& petition);

protected:
    void paintEvent(QPaintEvent* event) override;

private:
    PetitionTemplate m_petition;
};

class PetitionPanel : public QWidget {
    Q_OBJECT
public:
    explicit PetitionPanel(QWidget* parent = nullptr);

    PetitionTemplate currentResolvedPetition() const;

private slots:
    void onSavedTemplateSelected(int row);
    void createNewBlankTemplate();
    void saveCurrentTemplateWithName();
    void deleteSelectedSavedTemplate();

    void onTemplateFieldsEdited();
    void rebuildDynamicPlaceholdersForm();
    void refreshLivePreview();

    void insertPlaceholderTag(const QString& tagName);
    void exportPdfDialog();
    void printPetitionDialog();

private:
    void reloadSavedTemplatesList();
    void loadTemplateIntoEditors(const PetitionTemplate& tpl);

    QVector<PetitionTemplate> m_savedTemplates;
    PetitionTemplate m_activeTemplate;
    QHash<QString, QString> m_placeholderValues;
    bool m_updatingUi = false;

    // Left: Named Saved Templates Library
    QListWidget* m_savedList = nullptr;
    QLineEdit* m_templateNameEdit = nullptr;

    // Center: Template Editor + Live A4 Preview
    QPlainTextEdit* m_headerEdit = nullptr;
    QLineEdit* m_subjectEdit = nullptr;
    QLineEdit* m_dateEdit = nullptr;
    QPlainTextEdit* m_bodyEdit = nullptr;
    QLineEdit* m_signerNameEdit = nullptr;
    QLineEdit* m_signerTitleEdit = nullptr;
    QPlainTextEdit* m_footerEdit = nullptr;
    QFontComboBox* m_fontCombo = nullptr;
    QSpinBox* m_fontSizeSpin = nullptr;
    QDoubleSpinBox* m_marginSpin = nullptr;

    PetitionPreviewWidget* m_previewWidget = nullptr;

    // Right: Dynamic {{PLACEHOLDER}} Fill-In Form
    QWidget* m_dynamicFormContainer = nullptr;
    QFormLayout* m_dynamicFormLayout = nullptr;
};

} // namespace OkulToren
